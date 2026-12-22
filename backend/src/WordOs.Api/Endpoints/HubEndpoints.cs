using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using WordOs.Domain.Common;
using WordOs.Api.Reports;
using WordOs.Domain.Review;
using WordOs.Domain.Words;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Endpoints;

/// <summary>
/// The Skills Hub.
/// </summary>
/// <remarks>
/// Rule R1: the client renders <c>availability</c> verbatim and never computes
/// it. Whether a skill is startable depends on the spaced gap, the word's
/// current skill and the daily target — all server state. A client that worked
/// it out locally would drift the moment any of those changed.
/// </remarks>
public static class HubEndpoints
{
    /// <param name="ActiveSessionId">
    /// An unfinished session for this skill, if there is one.
    /// </param>
    /// <remarks>
    /// This is how a session survives the app being killed. The client stores
    /// nothing (rule R1, rule R4): it asks the hub, and the hub — which reads
    /// the same database the session lives in — says "you were in the middle of
    /// this one". Works on a reinstalled app and on a second device, which a
    /// locally-cached session id would not.
    /// </remarks>
    public sealed record SkillCardResponse(
        string Skill,
        string Availability,
        int DueWordCount,
        int SessionWordCount,
        string? Level,
        DateTimeOffset? NextDueAt,
        Guid? ActiveSessionId);

    public static IEndpointRouteBuilder MapHubEndpoints(
        this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/hub", GetAsync)
            .RequireAuthorization()
            .WithTags("Hub");

        return app;
    }

    private static async Task<IResult> GetAsync(
        string? timeZone,
        ClaimsPrincipal principal,
        WordOsDbContext db,
        WordOsConfiguration config,
        TimeProvider clock,
        CancellationToken ct)
    {
        var userId = principal.UserId();
        if (userId is null) return Results.Unauthorized();

        // Save the latest phone zone for a closed app. Older builds send only an offset.
        var zone = ReportWeek.PhoneZone(timeZone, RequestOrigin.Current?.UtcOffsetMinutes);
        if (zone != null)
        {
            var saved = await db.Users.Where(u => u.Id == userId).Select(u => u.TimeZone).SingleOrDefaultAsync(ct);
            if (saved != null && saved != zone && (!zone.StartsWith("offset:", StringComparison.Ordinal)
                || saved == "UTC" || saved.StartsWith("offset:", StringComparison.Ordinal)))
                await db.Users.Where(u => u.Id == userId && u.TimeZone == saved)
                    .ExecuteUpdateAsync(update => update.SetProperty(u => u.TimeZone, zone), ct);
        }
        var latest = await db.WeeklyReports.Where(r => r.UserId == userId).OrderByDescending(r => r.WeekEnd)
            .Select(r => new { r.Id, r.ViewedAt }).FirstOrDefaultAsync(ct);

        var now = clock.GetUtcNow();
        var todayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);

        var levels = await db.SkillLevels
            .Where(l => l.UserId == userId)
            .ToDictionaryAsync(l => l.Skill, ct);

        // One query for everything still in the pipeline, then the per-skill
        // counts are computed in memory. Five separate round trips per hub load
        // would be worse for a screen the learner opens constantly.
        var learning = await db.Words
            .Where(w => w.UserId == userId && w.State == WordState.Learning)
            .Include(w => w.Skills)
            .ToListAsync(ct);

        // A session that never finished being built is not one to resume.
        // StartAsync claims its row before generating the content (ADR-063), so
        // an AI refusal or a restart in between can leave a row with no
        // passage, no conversation and no items. Offering it as
        // `activeSessionId` would send the learner to an empty screen; leaving
        // it out means the next start clears it and builds a real one.
        var openSessions = await db.SkillSessions
            .Where(s => s.UserId == userId && !s.IsComplete)
            .Where(s => s.ContentText != null
                        || s.TranscriptJson != null
                        || s.Items.Any())
            .Select(s => new { s.Skill, s.Id })
            .ToListAsync(ct);

        var cards = new List<SkillCardResponse>();

        foreach (var skill in config.SkillsOrder)
        {
            var due = learning.Count(w => w.IsEligibleFor(skill, now));

            // The soonest a currently-waiting word becomes startable — this is
            // what the client shows as "next on …".
            var nextDueAt = learning
                .Where(w => w.CurrentSkill == skill && !w.IsEligibleFor(skill, now))
                .Select(w => w.SkillState(skill).AvailableAt)
                .Where(at => at is not null && at > now)
                .OrderBy(at => at)
                .FirstOrDefault();

            // The same cap the session applies (ADR-126).
            var target = SkillDuties.SittingSize(levels, skill, config);

            var active = openSessions.FirstOrDefault(s => s.Skill == skill)?.Id;

            cards.Add(new SkillCardResponse(
                Skill: skill.ToWire(),
                // An unfinished session is startable even when nothing new is
                // due — its words are already spoken for, and abandoning it is
                // the learner's decision to make, not a state to be stuck in.
                Availability: due > 0 || active is not null ? "AVAILABLE" : "EMPTY",
                DueWordCount: due,
                // Capped by the learner's daily target for this skill.
                SessionWordCount: Math.Min(due, target),
                // Null for Spelling, which carries no CEFR band (ADR-008).
                Level: levels.TryGetValue(skill, out var l)
                    ? l.UserSelectedLevel?.ToWire()
                    : null,
                NextDueAt: nextDueAt,
                ActiveSessionId: active));
        }

        var counts = await db.Words
            .Where(w => w.UserId == userId)
            .GroupBy(w => w.State)
            .Select(g => new { State = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        int CountOf(WordState state) =>
            counts.FirstOrDefault(c => c.State == state)?.Count ?? 0;

        var addedToday = await db.Words
            .CountAsync(w => w.UserId == userId && w.AddedAt >= todayStart, ct);

        // The challenge asks about words that have had a week to settle and
        // have not been recalled correctly yet, oldest first and capped at one
        // sitting (ADR-089, ADR-099). Loaded rather than counted in SQL because
        // ripeness is a domain rule and belongs in one place.
        var reviewable = await db.Words
            .Where(w => w.UserId == userId && w.ReviewPassedAt == null)
            .Select(w => new { w.AddedAt, w.State, w.LastReviewedAt })
            .ToListAsync(ct);

        var ripe = reviewable.Count(w =>
            w.State != WordState.Deleted &&
            WeeklyReviewPolicy.RipensAt(
                w.LastReviewedAt ?? w.AddedAt, config) <= now);

        var reviewWordCount = Math.Min(ripe, config.WeeklyReviewMaxWords);

        // When the next one ripens, for a learner with none ripe yet — the
        // first week has no challenge in it, and a card that only says
        // "unavailable" does not tell them it is coming (ADR-089).
        var opensAt = ripe > 0
            ? (DateTimeOffset?)null
            : reviewable
                .Where(w => w.State != WordState.Deleted)
                .Select(w => (DateTimeOffset?)WeeklyReviewPolicy.RipensAt(
                    w.LastReviewedAt ?? w.AddedAt, config))
                .OrderBy(at => at)
                .FirstOrDefault();

        var periodStart = now.AddDays(-config.WeeklyReviewPeriodDays);

        // Once this week's challenge is done, the card offers its words again
        // as practice instead of locking (ADR-120). Only then: while a
        // challenge is open, the card is the challenge.
        var practiceWords = reviewWordCount > 0
            ? 0
            : (await WeeklyReviewEndpoints.PracticeSourceAsync(
                db, userId.Value, ct)).Words.Count;

        return Results.Ok(new
        {
            unreadWeeklyReportId = latest?.ViewedAt == null ? latest?.Id : null,
            dailyProgress = new
            {
                wordsAddedToday = addedToday,
                dailyTarget = levels.TryGetValue(config.FirstSkill, out var first)
                    ? first.DailyTargetWords
                    : config.DefaultDailyTarget,
            },
            skills = cards,
            weeklyReview = new
            {
                available = reviewWordCount > 0,
                wordCount = reviewWordCount,
                periodStart,
                // No longer always null: it is the date the first words ripen,
                // so a learner in their first week is told when rather than
                // only that they cannot start.
                nextAvailableAt = opensAt,
                // Behind the cap of fifty. The card can then say that finishing
                // this sitting is not the end of it (ADR-089).
                wordsWaitingAfterThis = Math.Max(
                    0, ripe - config.WeeklyReviewMaxWords),
                practiceAvailable = practiceWords > 0,
                practiceWordCount = practiceWords,
            },
            vocabulary = new
            {
                learning = CountOf(WordState.Learning),
                active = CountOf(WordState.Active),
                archived = CountOf(WordState.Archived),
            },
        });
    }
}
