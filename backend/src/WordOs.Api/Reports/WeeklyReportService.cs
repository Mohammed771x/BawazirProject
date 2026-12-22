using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using WordOs.Api.Admin;
using WordOs.Api.Progress;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Missions;
using WordOs.Domain.Progress;
using WordOs.Domain.Review;
using WordOs.Infrastructure.Persistence;
using static WordOs.Domain.Analytics.AnalyticsEventNames;

namespace WordOs.Api.Reports;

public sealed class WeeklyReportService(
    WordOsDbContext db, TimeProvider clock, WordOsConfiguration config,
    IOptions<WeeklyReportOptions> settings, IOptions<StudentProgressOptions> progress,
    IOptions<AdminIntelOptions> intel, ILogger<WeeklyReportService> logger)
{
    private WeeklyReportOptions Options => settings.Value;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task GenerateDueAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        // UTC+14 is the first place a learning week can close. Avoid loading
        // every profile on every poll once its report has already been stored.
        var firstZone = TimeZoneInfo.CreateCustomTimeZone("UTC+14", TimeSpan.FromHours(14), "UTC+14", "UTC+14");
        var newest = ReportWeek.LastClosed(now, firstZone, Options.ReportDay);
        var newestStart = newest.Start;
        var latestPossibleClose = newest.Until.AddHours(26); // UTC-12
        Guid? cursor = null;
        while (true)
        {
            var query = db.Users.AsNoTracking().Where(u =>
                u.Role == UserRole.User && u.OnboardingStage == OnboardingStage.Complete
                && u.CreatedAt < latestPossibleClose
                && !db.WeeklyReports.Any(r => r.UserId == u.Id && r.WeekStart == newestStart));
            if (cursor is { } after) query = query.Where(u => u.Id.CompareTo(after) > 0);
            var batch = await query.OrderBy(u => u.Id).Take(Options.BatchSize)
                .Select(u => new
                {
                    u.Id, u.TimeZone, u.CreatedAt, u.WeeklyGoalDays,
                    Offset = u.TimeZone == "UTC" ? db.DailyMissions.Where(m => m.UserId == u.Id)
                        .OrderByDescending(m => m.CreatedAt).Select(m => (int?)m.UtcOffsetMinutes).FirstOrDefault() : null,
                    Last = db.WeeklyReports.Where(r => r.UserId == u.Id).Max(r => (DateOnly?)r.WeekEnd),
                }).ToListAsync(ct);
            if (batch.Count == 0) break;
            foreach (var user in batch)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var zone = ReportWeek.Resolve(user.TimeZone, user.Offset, Options.DefaultTimeZone);
                    var latest = ReportWeek.LastClosed(now, zone, Options.ReportDay);
                    // Start at the latest closed week on rollout. After that, catch up oldest first.
                    var end = user.Last is { } last && last.DayOfWeek == Options.ReportDay
                        ? last.AddDays(7) : latest.End;
                    for (; end <= latest.End; end = end.AddDays(7))
                    {
                        var week = new ReportWeek(end, zone);
                        if (user.CreatedAt >= week.Until || user.Last >= week.Start) continue;
                        await StoreAsync(user.Id, week, user.CreatedAt,
                            user.WeeklyGoalDays ?? Math.Clamp(progress.Value.DefaultWeeklyGoalDays, 1, 7), ct);
                    }
                }
                catch (Exception e) when (!ct.IsCancellationRequested)
                {
                    logger.LogError(e, "Couldn't generate a weekly report for {UserId}. Will retry next poll.", user.Id);
                }
            }
            cursor = batch[^1].Id;
            if (batch.Count < Options.BatchSize) break;
        }
    }

    private async Task StoreAsync(Guid id, ReportWeek week, DateTimeOffset created, int goal, CancellationToken ct)
    {
        try
        {
            await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear();
                await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
                if (await db.WeeklyReports.AnyAsync(r => r.UserId == id && r.WeekStart == week.Start, ct)) return;

                var stats = await ReadAsync(id, week, ct);
                var previousWeek = new ReportWeek(week.End.AddDays(-7), week.Zone);
                WeeklyFigures? previous = null;
                if (created <= previousWeek.From)
                {
                    var frozen = await db.WeeklyReports.Where(r => r.UserId == id && r.WeekEnd == previousWeek.End)
                        .Select(r => r.ReportDataJson).SingleOrDefaultAsync(ct);
                    // The first report can still compare against the week before rollout.
                    previous = frozen == null ? await ReadAsync(id, previousWeek, ct)
                        : JsonSerializer.Deserialize<ReportSnapshot>(frozen, Json)!.Stats;
                }
                var snapshot = ReportSnapshot.Create(week, stats, previous, goal, progress.Value);
                db.WeeklyReports.Add(new WeeklyReport
                {
                    UserId = id, WeekStart = week.Start, WeekEnd = week.End, GeneratedAt = clock.GetUtcNow(),
                    TotalWordsAdded = stats.Added, TotalWordsActivated = stats.Activated,
                    LearningDays = stats.LearningDays, LearningSessions = stats.Sessions,
                    LearningDuration = stats.DurationMs, GoalMet = snapshot.GoalMet,
                    DailyMissionCompletionRate = stats.MissionRate, WeeklyReviewAccuracy = stats.Review.OverallAccuracy,
                    ReportDataJson = JsonSerializer.Serialize(snapshot, Json),
                });
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            });
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
               { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_weekly_reports_user_id_week_start" })
        {
            // Another API instance published the same week first.
        }
        finally { db.ChangeTracker.Clear(); }
    }

    private static readonly string[] Evidence =
    [
        SkillAttemptSubmitted, "answer_submitted", SpeakingWordEvaluated, ReviewAnswered, LearningSessionStarted, LearningSessionEnded,
    ];

    private async Task<WeeklyFigures> ReadAsync(Guid id, ReportWeek week, CancellationToken ct)
    {
        var from = week.From;
        var until = week.Until;
        var words = db.Words.IgnoreQueryFilters().Where(w => w.UserId == id && w.AddedAt < until);
        var vocabulary = await words.GroupBy(w => 1).Select(g => new
        {
            Added = g.Count(w => w.AddedAt >= from),
            Completed = g.Count(w => w.MaturedAt >= from && w.MaturedAt < until),
            Activated = g.Count(w => w.ActivatedAt >= from && w.ActivatedAt < until),
            Active = g.Count(w => w.ActivatedAt < until && (w.ArchivedAt == null || w.ArchivedAt >= until)
                && (w.DeletedAt == null || w.DeletedAt >= until)),
        }).SingleOrDefaultAsync(ct);
        var passed = await words.SelectMany(w => w.Events).CountAsync(e =>
            e.Type == WordEventType.SkillPassed && e.CreatedAt >= from && e.CreatedAt < until, ct);

        var log = await db.AnalyticsEvents.AsNoTracking()
            .Where(e => e.UserId == id && e.OccurredAt >= from && e.OccurredAt < until &&
                (e.Source == AnalyticsSource.Server && Evidence.Contains(e.Name)
                    || e.Name == ScreenLeft && e.SessionId != null))
            .ToListAsync(ct);
        foreach (var entry in log) entry.UseCanonicalName();
        var reviews = db.WeeklyReviews.Where(r => r.UserId == id && r.Purpose != ReviewPurpose.Film);
        var regular = await reviews.Where(r => r.Purpose == ReviewPurpose.Weekly && r.StartedAt < until
            && (r.CompletedAt == null || r.CompletedAt >= from)).Select(r => r.Id).ToHashSetAsync(ct);
        var review = ReportSnapshot.Review(log.Where(e => e.Name == ReviewAnswered
            && e.SessionId is { } session && regular.Contains(session)));

        var practiced = log.Where(e => (e.Name is SkillAttemptSubmitted or SpeakingWordEvaluated or ReviewAnswered)
            && e.WordId != null).Select(e => e.WordId!.Value).ToHashSet();
        practiced.UnionWith(await db.WordReinforcements.Where(r => r.UserId == id
            && r.SourceType != ReinforcementSource.WeeklyFilm && r.ReviewedAt >= from && r.ReviewedAt < until)
            .Select(r => r.WordId).ToListAsync(ct));

        var sessions = db.SkillSessions.Where(s => s.UserId == id);
        var finished = await sessions.Where(s => s.IsComplete && s.CompletedAt >= from && s.CompletedAt < until)
            .Select(s => new { s.Id, s.StartedAt, s.CompletedAt, s.IsPractice }).ToListAsync(ct);
        finished.AddRange(await reviews.Where(r => r.IsComplete && r.CompletedAt >= from && r.CompletedAt < until)
            .Select(r => new { r.Id, r.StartedAt, r.CompletedAt, r.IsPractice }).ToListAsync(ct));
        var finishedIds = finished.Select(s => s.Id).ToArray();
        var started = await db.AnalyticsEvents.Where(e => e.UserId == id && e.Source == AnalyticsSource.Server
                && e.Name == LearningSessionStarted && e.SessionId.HasValue && finishedIds.Contains(e.SessionId.Value)
                && e.OccurredAt < until).Select(e => e.SessionId!.Value).ToHashSetAsync(ct);
        finished.RemoveAll(s => !started.Contains(s.Id));
        var days = finished.Select(s => week.Day(s.CompletedAt!.Value)).Distinct().Order().ToArray();
        var official = finished.Count(s => !s.IsPractice);

        var missions = await db.DailyMissions.Where(m => m.UserId == id && m.MissionDate >= week.Start
                && m.MissionDate <= week.End && m.MissionType != MissionType.WeeklyFilm && m.TotalItems > 0)
            .Select(m => m.CompletedAt).ToListAsync(ct);
        var done = missions.Count(at => at < until);
        var duration = Duration(log, finished.Where(s => !s.IsPractice)
            .ToDictionary(s => s.Id, s => (s.StartedAt, s.CompletedAt)), from, intel.Value);
        return new(vocabulary?.Added ?? 0, practiced.Count, vocabulary?.Completed ?? 0,
            vocabulary?.Activated ?? 0, vocabulary?.Active ?? 0, days.Length, official, finished.Count - official,
            passed, duration, days, missions.Count, done, ReportSnapshot.Share(done, missions.Count),
            config.SkillsOrder.Select(skill => ReportSnapshot.Skill(skill, log)).ToArray(), review);
    }

    // A screen clock, an end measurement and wall time are alternatives, never additive.
    private static long? Duration(List<AnalyticsEvent> log,
        Dictionary<Guid, (DateTimeOffset StartedAt, DateTimeOffset? CompletedAt)> completed,
        DateTimeOffset from, AdminIntelOptions options)
    {
        var starts = log.Where(e => e.Name == LearningSessionStarted && e.SessionId != null
            && IntelMetrics.Prop<bool?>(e, "practice") != true).Select(e => e.SessionId!.Value);
        var activity = log.Where(e => e.SessionId.HasValue).ToLookup(e => e.SessionId!.Value);
        double total = 0;
        var measured = false;
        foreach (var id in starts.Union(completed.Keys))
        {
            var events = activity[id];
            var screen = events.Where(e => e.Name == ScreenLeft && LearningTime.CountsForegroundOnly(e))
                .Sum(e => Math.Min((e.OccurredAt - from).TotalMilliseconds,
                    LearningTime.ScreenMs(e, () => AppUsage.None)));
            var end = events.FirstOrDefault(e => e.Name == LearningSessionEnded);
            var (start, finish) = completed.GetValueOrDefault(id);
            var ms = LearningTime.Of(screen, start < from && finish != null ? null : end?.DurationMs,
                start < from ? from : start, finish, TimeSpan.FromMinutes(options.SessionCapMinutes));
            if (ms is > 0) { total += ms.Value; measured = true; }
        }
        return measured ? (long)Math.Round(total) : completed.Count > 0 || starts.Any() ? null : 0;
    }
}
