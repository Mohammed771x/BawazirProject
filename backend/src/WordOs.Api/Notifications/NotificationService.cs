using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WordOs.Api.Endpoints;
using WordOs.Api.Missions;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Missions;
using WordOs.Domain.Notifications;
using WordOs.Domain.Review;
using WordOs.Domain.Users;
using WordOs.Domain.Words;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Notifications;

/// <summary>What a phone says happened to a notification it was given.</summary>
public sealed record NotificationReport(Guid Id, NotificationEventType Event, DateTimeOffset? At, string? Reason);

/// <summary>
/// Keeps one learner's phone holding the right notifications (ADR-147).
/// </summary>
/// <remarks>
/// <para>The phone and the server speak in one exchange. The phone says what
/// happened to the notifications it had, and is given the ones it should have.
/// It asks again whenever the app is opened, left, or a lesson ends — which is
/// what takes back a mission reminder once the mission is done.</para>
///
/// <para>Nothing here reaches the pipeline. It reads words and missions and
/// writes to neither.</para>
/// </remarks>
public sealed class NotificationService(
    WordOsDbContext db,
    WordOsConfiguration config,
    NotificationSettingsStore store,
    DailyMissionSettingsStore missionStore,
    NotificationAttribution attribution,
    TimeProvider clock)
{
    private const string LockScope = "notifications";

    // ── Preferences ──────────────────────────────────────────────────────────

    /// <param name="startEnabled">
    /// For a learner the server has never asked about: what the switch on their
    /// phone said before the setting moved here.
    /// </param>
    private async Task<NotificationPreferences> PreferencesAsync(
        Guid userId, string? timeZone, bool startEnabled, NotificationSettings settings, DateTimeOffset now,
        CancellationToken ct)
    {
        var known = ZoneOf(timeZone) is null ? null : timeZone;
        var preferences = await db.NotificationPreferences.FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (preferences is null)
        {
            preferences = NotificationPreferences.Create(userId, settings, known ?? "UTC", now, startEnabled);
            db.NotificationPreferences.Add(preferences);
        }
        else if (known is not null) preferences.MoveTo(known, now);
        return preferences;
    }

    public async Task<object> GetPreferencesAsync(Guid userId, CancellationToken ct)
    {
        await using var held = await RowLock.AcquireAsync(db, LockScope, userId, ct);
        var settings = await store.GetAsync(ct);
        var preferences = await PreferencesAsync(userId, null, true, settings, clock.GetUtcNow(), ct);
        await db.SaveChangesAsync(ct);
        return View(preferences, settings, await missionStore.GetAsync(ct));
    }

    public sealed record PreferencesRequest(
        bool NotificationsEnabled, string? PreferredTime, string? QuietHoursStart, string? QuietHoursEnd,
        bool SkillNotificationsEnabled, bool ReviewNotificationsEnabled, bool DailyMissionNotificationsEnabled,
        bool WeeklyFilmNotificationsEnabled, bool ProgressNotificationsEnabled);

    public async Task<IResult> SavePreferencesAsync(Guid userId, PreferencesRequest wanted, CancellationToken ct)
    {
        if (WireTime(wanted.PreferredTime) is not { } time)
            return Problems.BadRequest("INVALID_TIME", "Choose morning, afternoon or evening.");
        if (!TimeOnly.TryParseExact(wanted.QuietHoursStart, "HH:mm", out var from)
            || !TimeOnly.TryParseExact(wanted.QuietHoursEnd, "HH:mm", out var until))
            return Problems.BadRequest("INVALID_QUIET_HOURS", "Quiet hours are written HH:mm.");

        var settings = await store.GetAsync(ct);

        // Accepted, this would be a switch that is on and does nothing.
        if (new QuietHours(from, until).Contains(new TimeOnly(settings.HourOf(time), 0)))
            return Problems.BadRequest("QUIET_HOURS_COVER_TIME", "The quiet hours cover the time you chose.");

        await using var held = await RowLock.AcquireAsync(db, LockScope, userId, ct);
        var now = clock.GetUtcNow();
        var preferences = await PreferencesAsync(userId, null, true, settings, now, ct);
        var before = preferences.NotificationsEnabled;
        preferences.Change(wanted.NotificationsEnabled, time, from, until, wanted.SkillNotificationsEnabled,
            wanted.ReviewNotificationsEnabled, wanted.DailyMissionNotificationsEnabled,
            wanted.WeeklyFilmNotificationsEnabled, wanted.ProgressNotificationsEnabled, now);
        if (before != preferences.NotificationsEnabled)
            await SwitchedAsync(userId, preferences.NotificationsEnabled, "app", now, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(View(preferences, settings, await missionStore.GetAsync(ct)));
    }

    private static object View(NotificationPreferences p, NotificationSettings s, DailyMissionSettings missions) => new
    {
        notificationsEnabled = p.NotificationsEnabled,
        preferredTime = p.PreferredTime.ToWire(),
        timeZone = p.TimeZone,
        quietHoursStart = p.QuietHoursStart.ToString("HH:mm"),
        quietHoursEnd = p.QuietHoursEnd.ToString("HH:mm"),
        skillNotificationsEnabled = p.SkillNotificationsEnabled,
        reviewNotificationsEnabled = p.ReviewNotificationsEnabled,
        dailyMissionNotificationsEnabled = p.DailyMissionNotificationsEnabled,
        weeklyFilmNotificationsEnabled = p.WeeklyFilmNotificationsEnabled,
        progressNotificationsEnabled = p.ProgressNotificationsEnabled,
        // While the film is off, the app does not offer a choice about it.
        weeklyFilmAvailable = missions.Enabled && missions.FilmEnabled,
        // What each choice means, so the app can say the hour and not hold it.
        times = Enum.GetValues<PreferredTime>().Select(t => new { time = t.ToWire(), hour = s.HourOf(t) }),
    };

    // ── The exchange ─────────────────────────────────────────────────────────

    public async Task<object> SyncAsync(
        Guid userId, string? timeZone, string language, bool allowed, bool startEnabled,
        IReadOnlyList<NotificationReport> reports, CancellationToken ct)
    {
        await using var held = await RowLock.AcquireAsync(db, LockScope, userId, ct);

        var now = clock.GetUtcNow();
        var settings = await store.GetAsync(ct);
        var preferences = await PreferencesAsync(userId, timeZone, startEnabled, settings, now, ct);
        var before = preferences.SystemPermission;
        if (preferences.ReportPermission(allowed, now) && preferences.NotificationsEnabled && (before ?? true) != allowed)
            await SwitchedAsync(userId, allowed, "system", now, ct);

        // First what the clock says, then what the phone does: it may know that
        // one of those never went off.
        await SendDueAsync(now, ct);
        await ApplyAsync(userId, reports, now, ct);
        await db.SaveChangesAsync(ct);

        var zone = ZoneOf(preferences.TimeZone) ?? OffsetZone();
        var campaigns = await db.NotificationCampaigns
            .Where(c => c.IsActive && c.Language == language).OrderBy(c => c.Id).ToListAsync(ct);

        IReadOnlyList<PlannedNotification> plan = [];
        if (allowed && settings.Enabled && preferences.NotificationsEnabled)
        {
            // Everything that is no longer only a plan — including one a phone with
            // a fast clock raised before its time by this one.
            var past = await db.NotificationLogs.AsNoTracking()
                .Where(n => n.UserId == userId && (n.ScheduledAt <= now || n.Status != NotificationStatus.Scheduled)
                            && n.Status != NotificationStatus.Cancelled && n.Status != NotificationStatus.Failed)
                .Select(n => new PastNotification(n.NotificationType, n.DutyKey, n.ScheduledAt)).ToListAsync(ct);
            plan = NotificationPlanner.Plan(
                await FactsAsync(userId, zone, now, ct), preferences, settings, config, zone, past,
                situation => campaigns.Any(c => c.Situation == situation), now);
        }

        var given = await ReconcileAsync(userId, plan, campaigns, language, now, ct);

        return new
        {
            notifications = given.Select(g => new
            {
                id = g.Log.Id,
                type = g.Log.NotificationType.ToWire(),
                title = g.Log.Title,
                body = g.Log.Body,
                deepLink = g.Log.DeepLink,
                // The learner's own clock, which is what the phone sets it by.
                localTime = g.Local.ToString("yyyy-MM-dd'T'HH:mm"),
            }),
            preferences = View(preferences, settings, await missionStore.GetAsync(ct)),
        };
    }

    /// <summary>Brings the stored plan level with the one just made.</summary>
    /// <remarks>
    /// A notification that is still right keeps its row, so what the phone
    /// already holds and what is stored go by one id even when the reply that
    /// carried it was lost.
    /// </remarks>
    private async Task<List<(NotificationLog Log, DateTime Local)>> ReconcileAsync(
        Guid userId, IReadOnlyList<PlannedNotification> plan, List<NotificationCampaign> campaigns, string language,
        DateTimeOffset now, CancellationToken ct)
    {
        var pending = await db.NotificationLogs
            .Where(n => n.UserId == userId && n.Status == NotificationStatus.Scheduled && n.ScheduledAt > now)
            .ToListAsync(ct);
        var kept = plan.ToDictionary(p => p, p => pending.FirstOrDefault(n => n.DutyKey == p.DutyKey && n.ScheduledAt == p.At));

        foreach (var gone in pending.Except(kept.Values.OfType<NotificationLog>()))
        {
            if (gone.Cancel()) Note(gone, NotificationEventType.Cancelled, now);
        }
        // Before anything is added: one duty may have moved to another hour,
        // and the index allows it a single live row.
        await db.SaveChangesAsync(ct);

        var result = new List<(NotificationLog, DateTime)>();
        foreach (var p in plan)
        {
            var campaign = Choose(campaigns.Where(c => c.Situation == p.Situation).ToList(), userId, p.DutyKey);
            var title = NotificationText.Render(campaign.TitleTemplate, language, p.Values);
            var body = NotificationText.Render(campaign.BodyTemplate, language, p.Values);

            if (kept[p] is { } same)
            {
                same.Reword(campaign, title, body, p.WordId, p.MissionId);
                result.Add((same, p.Local));
                continue;
            }

            var log = NotificationLog.Schedule(userId, campaign, title, body,
                NotificationText.RenderLink(campaign.DeepLink, p.Values.Skill), p.DutyKey, p.At, p.WordId,
                p.Values.Skill, p.MissionId, now);
            db.NotificationLogs.Add(log);
            Note(log, NotificationEventType.Scheduled, now, new { at = p.At });
            result.Add((log, p.Local));
        }
        await db.SaveChangesAsync(ct);

        // A plan is remade several times a day, and a notification nobody ever
        // saw says nothing after a day of being able to ask about it.
        var old = now.AddDays(-1);
        await db.NotificationLogs
            .Where(n => n.UserId == userId && n.Status == NotificationStatus.Cancelled && n.CreatedAt < old)
            .ExecuteDeleteAsync(ct);

        return result;
    }

    /// <summary>
    /// One of the ways of saying it, the same one every time the same duty is
    /// planned for the same learner.
    /// </summary>
    private static NotificationCampaign Choose(IReadOnlyList<NotificationCampaign> ways, Guid userId, string dutyKey) =>
        ways[(int)(BitConverter.ToUInt32(SHA256.HashData(Encoding.UTF8.GetBytes($"{userId:N}:{dutyKey}"))) % (uint)ways.Count)];

    // ── What the phone reports ───────────────────────────────────────────────

    private async Task ApplyAsync(
        Guid userId, IReadOnlyList<NotificationReport> reports, DateTimeOffset now, CancellationToken ct)
    {
        if (reports.Count == 0) return;
        var ids = reports.Select(r => r.Id).Distinct().ToList();
        // The learner's own, whatever ids were sent.
        var logs = await db.NotificationLogs.Where(n => n.UserId == userId && ids.Contains(n.Id)).ToDictionaryAsync(n => n.Id, ct);

        // In the order they happen, so a delivery and a tap reported together
        // leave the row opened.
        foreach (var report in reports.OrderBy(r => r.Event))
        {
            if (!logs.TryGetValue(report.Id, out var log)) continue;
            if (report.Event != NotificationEventType.Failed
                && log.Status is NotificationStatus.Cancelled or NotificationStatus.Failed
                && !await ReviveAsync(log, now, ct)) continue;

            switch (report.Event)
            {
                case NotificationEventType.Delivered:
                    if (log.Deliver(now)) Note(log, NotificationEventType.Delivered, log.DeliveredAt!.Value);
                    break;

                case NotificationEventType.Failed:
                    if (log.Fail(report.Reason ?? "unknown"))
                        Note(log, NotificationEventType.Failed, now, new { reason = log.FailureReason });
                    break;

                case NotificationEventType.Opened when log.Open(report.At?.ToUniversalTime() ?? now, now):
                    Note(log, NotificationEventType.Opened, log.OpenedAt!.Value);
                    ServerEvents.Add(db, userId, AnalyticsEventNames.NotificationOpened, log.OpenedAt!.Value,
                        wordId: log.RelatedWordId, skill: log.RelatedSkill,
                        props: new { notificationId = log.Id, type = log.NotificationType.ToWire() },
                        eventId: AnalyticsEventId.From(AnalyticsEventNames.NotificationOpened, log.Id));
                    await attribution.LinkEarlierAsync(log, ct);
                    break;
            }
        }
    }

    /// <summary>
    /// Something taken back, or thought lost, was shown after all: usually the
    /// reply that would have replaced it never reached the phone. What the learner saw is what
    /// counts, unless the same duty has since been announced again.
    /// </summary>
    private async Task<bool> ReviveAsync(NotificationLog log, DateTimeOffset now, CancellationToken ct)
    {
        var other = await db.NotificationLogs.FirstOrDefaultAsync(
            n => n.UserId == log.UserId && n.DutyKey == log.DutyKey && n.Id != log.Id
                 && n.Status != NotificationStatus.Cancelled && n.Status != NotificationStatus.Failed, ct);
        if (other is null) return true;
        if (other.ScheduledAt <= now || !other.Cancel()) return false;
        Note(other, NotificationEventType.Cancelled, now);
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>
    /// Marks sent every notification whose time has come, whoever's it is.
    /// </summary>
    /// <remarks>
    /// Done when any learner's phone asks, because nothing runs on a timer here:
    /// a job that woke the database every few minutes would keep it awake all
    /// day (ADR-077). One statement, so two requests cannot both send one.
    /// </remarks>
    private Task SendDueAsync(DateTimeOffset now, CancellationToken ct) => db.Database.ExecuteSqlAsync($"""
        WITH due AS (
            UPDATE notification_logs SET "Status" = 'Sent', "SentAt" = "ScheduledAt"
            WHERE "Status" = 'Scheduled' AND "ScheduledAt" <= {now}
            RETURNING "Id", "UserId", "ScheduledAt")
        INSERT INTO notification_events ("Id", "NotificationId", "UserId", "EventType", "Timestamp")
        SELECT md5('Sent:' || "Id"::text)::uuid, "Id", "UserId", 'Sent', "ScheduledAt" FROM due
        ON CONFLICT DO NOTHING
        """, ct);

    private void Note(NotificationLog log, NotificationEventType type, DateTimeOffset at, object? properties = null)
    {
        // Cancelled and planned again on one id, or a repeat inside one report.
        var e = NotificationEvent.Record(log.Id, log.UserId, type, at,
            properties: properties is null ? null : JsonSerializer.Serialize(properties));
        if (db.NotificationEvents.Local.All(x => x.Id != e.Id)) db.NotificationEvents.Add(e);
    }

    /// <summary>
    /// Notifications were turned on or off, in the app or in the phone's own
    /// settings — with the last one they had received, which is the best clue
    /// to what they had had enough of.
    /// </summary>
    private async Task SwitchedAsync(Guid userId, bool on, string where, DateTimeOffset now, CancellationToken ct)
    {
        var last = await db.NotificationLogs.AsNoTracking()
            .Where(n => n.UserId == userId && n.ScheduledAt <= now
                        && n.Status != NotificationStatus.Cancelled && n.Status != NotificationStatus.Failed)
            .OrderByDescending(n => n.ScheduledAt).FirstOrDefaultAsync(ct);
        ServerEvents.Add(db, userId,
            on ? AnalyticsEventNames.NotificationsTurnedOn : AnalyticsEventNames.NotificationsTurnedOff, now,
            props: new { where, notificationId = last?.Id, lastType = last?.NotificationType.ToWire() });
    }

    // ── What the planner is told ─────────────────────────────────────────────

    private async Task<PlannerFacts> FactsAsync(Guid userId, TimeZoneInfo zone, DateTimeOffset now, CancellationToken ct)
    {
        var missions = await missionStore.GetAsync(ct);
        var today = NotificationPlanner.DayIn(now, zone);
        DateTimeOffset StartOf(DateOnly day)
        {
            var local = day.ToDateTime(TimeOnly.MinValue);
            if (zone.IsInvalidTime(local)) local = local.AddHours(1);
            return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
        }
        var from = StartOf(today);

        var owned = await db.Words.AsNoTracking().Where(w => w.UserId == userId)
            .Select(w => new { w.Id, w.Text, w.AddedAt, w.LastReviewedAt, w.ReviewPassedAt }).ToListAsync(ct);
        var active = await db.Words.AsNoTracking()
            .Where(w => w.UserId == userId
                        && (w.State == WordState.Learning || w.Skills.Any(s => s.LastAttemptAt >= from)))
            .Include(w => w.Skills).ToListAsync(ct);
        var mission = await db.DailyMissions.AsNoTracking()
            .Where(m => m.UserId == userId && m.MissionDate == today)
            .Select(m => new MissionToday(m.Id, m.MissionType, m.Status, m.TotalItems - m.CompletedItems))
            .FirstOrDefaultAsync(ct);
        var reviewed = await db.ActivityEvents.AnyAsync(
            e => e.UserId == userId && e.Type == ActivityType.ReviewCompleted && e.CreatedAt >= from, ct);
        var levels = await db.SkillLevels.AsNoTracking().Where(l => l.UserId == userId).ToDictionaryAsync(l => l.Skill, ct);
        var films = missions.Enabled && missions.FilmEnabled
            ? await db.WeeklyFilms.AsNoTracking().Where(f => f.UserId == userId)
                .OrderByDescending(f => f.CycleStart).Take(2)
                .Select(f => new { f.CycleStart, f.Status, f.WatchedAt, f.WordIds }).ToListAsync(ct)
            : [];

        var judged = active.SelectMany(w => w.Skills).Where(s => s.LastAttemptAt >= from).Select(s => s.Skill).ToHashSet();

        // Only for a learner who may have a day with nothing due. It is their
        // whole history, and a word due now is still due on every day planned.
        List<WordEvidence>? evidence = null;
        if (missions is { Enabled: true, ReinforcementEnabled: true } && owned.Count > 0
            && !active.Any(w => w.CurrentSkill is { } skill && !judged.Contains(skill) && w.IsEligibleFor(skill, now)))
            evidence = await ReinforcementEvidence.LoadAsync(db, userId, missions, now, ct);
        var texts = owned.ToDictionary(w => w.Id, w => w.Text);

        return new PlannerFacts(
            Learning: active.Where(w => w.State == WordState.Learning).ToList(),
            OwnedWords: owned.Count,
            JudgedToday: judged,
            SittingSize: skill => SkillDuties.SittingSize(levels, skill, config),
            RipeAt: owned.Where(w => w.ReviewPassedAt is null)
                .Select(w => WeeklyReviewPolicy.RipensAt(w.LastReviewedAt ?? w.AddedAt, config)).ToList(),
            ReviewedToday: reviewed,
            MissionsEnabled: missions.Enabled,
            Mission: missions.Enabled ? mission : null,
            DifficultAt: at => evidence is null ? [] : ReinforcementPolicy.Select(evidence, missions, at).Selected
                .Where(s => texts.ContainsKey(s.Evidence.WordId))
                .Select(s => (s.Evidence.WordId, texts[s.Evidence.WordId])).ToList(),
            FilmOn: day =>
            {
                if (!DailyMissionService.IsRestDay(missions, day)) return null;
                var week = LearningWeek.Containing(day, missions.WeekStartsOn);
                // One that could not be made is not announced; the day still
                // has its mission.
                if (films.FirstOrDefault(f => f.CycleStart == week.Start) is { } made)
                    return made.WatchedAt is null && made.Status != FilmStatus.Failed
                        ? new FilmDay($"{week.Start:yyyyMMdd}", made.WordIds.Cast<Guid?>().FirstOrDefault())
                        : null;
                var start = StartOf(week.Start);
                var words = owned.Where(w => w.AddedAt >= start).OrderBy(w => w.AddedAt).ToList();
                return words.Count < missions.FilmMinWords || words.Count == 0
                    ? null : new FilmDay($"{week.Start:yyyyMMdd}", words[0].Id);
            });
    }

    // ── Small things ─────────────────────────────────────────────────────────

    private static PreferredTime? WireTime(string? wire) =>
        Enum.GetValues<PreferredTime>().Where(t => t.ToWire() == wire).Select(t => (PreferredTime?)t).FirstOrDefault();

    private static TimeZoneInfo? ZoneOf(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 64 && name != "UTC"
        && TimeZoneInfo.TryFindSystemTimeZoneById(name, out var zone) ? zone : null;

    /// <summary>
    /// For a phone whose zone has no name this machine knows: a clock the same
    /// distance from UTC, which is right until its next clock change.
    /// </summary>
    private TimeZoneInfo OffsetZone()
    {
        var offset = TimeSpan.FromMinutes(RequestOrigin.Current?.UtcOffsetMinutes ?? config.ReportingUtcOffsetHours * 60);
        return TimeZoneInfo.CreateCustomTimeZone("phone", offset, "phone", "phone");
    }
}
