using Microsoft.EntityFrameworkCore;
using WordOs.Domain.Common;
using WordOs.Domain.Missions;
using WordOs.Domain.Sessions;
using WordOs.Domain.Words;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Missions;

/// <summary>
/// Reads what a learner has got wrong, from the records that already hold it.
/// </summary>
/// <remarks>
/// No new counters: the exercise items, the word events and the reviews are the
/// history, supplemental rounds included, and this only adds them up. Free
/// practice is left out, as everywhere, except the rounds that really asked
/// about a word.
/// </remarks>
public static class ReinforcementEvidence
{
    private readonly record struct Asked(Guid WordId, int Attempts, int Wrong, bool FirstRight, DateTimeOffset At);

    public static async Task<List<WordEvidence>> LoadAsync(
        WordOsDbContext db, Guid userId, DailyMissionSettings settings, DateTimeOffset now, CancellationToken ct)
    {
        var words = await db.Words.AsNoTracking()
            .Where(w => w.UserId == userId && (w.State == WordState.Active || w.State == WordState.Learning))
            .Select(w => new { w.Id, w.AddedAt })
            .ToListAsync(ct);
        if (words.Count == 0) return [];

        var items = await (
            from i in db.SessionItems.AsNoTracking()
            join s in db.SkillSessions.AsNoTracking() on i.SessionId equals s.Id
            where s.UserId == userId && !s.IsPractice && i.WordId != null && i.Attempts > 0
            select new
            {
                WordId = i.WordId!.Value, i.Attempts, i.FirstAttemptCorrect, i.IsCleared,
                i.Type, i.LastAnswer, i.CorrectAnswer, At = s.CompletedAt ?? s.StartedAt,
            }).ToListAsync(ct);

        var reviews = await (
            from i in db.WeeklyReviewItems.AsNoTracking()
            join r in db.WeeklyReviews.AsNoTracking() on i.ReviewId equals r.Id
            where r.UserId == userId && i.WordId != null && i.Attempts > 0
            select new
            {
                WordId = i.WordId!.Value, i.Attempts, i.FirstAttemptCorrect, i.IsCleared,
                At = i.AnsweredAt ?? r.StartedAt,
            }).ToListAsync(ct);

        // Speaking has no items: it is judged once, as a conversation, and the
        // judgement is the attempt.
        var spoken = await (
            from e in db.WordEvents.AsNoTracking()
            join w in db.Words.AsNoTracking() on e.WordId equals w.Id
            where w.UserId == userId && e.Skill == SkillType.Speaking
                  && (e.Type == WordEventType.SkillPassed || e.Type == WordEventType.SkillFailed)
            select new { e.WordId, Passed = e.Type == WordEventType.SkillPassed, e.CreatedAt }).ToListAsync(ct);

        var asked = items.Select(i => new Asked(i.WordId, i.Attempts,
                Wrong(i.Attempts, i.FirstAttemptCorrect, i.IsCleared,
                    i.Type != SessionItemType.WritingTask && string.Equals(
                        i.LastAnswer?.Trim(), i.CorrectAnswer, StringComparison.OrdinalIgnoreCase)),
                i.FirstAttemptCorrect == true, i.At))
            .Concat(reviews.Select(i => new Asked(i.WordId, i.Attempts,
                Wrong(i.Attempts, i.FirstAttemptCorrect, i.IsCleared, lastWasRight: false),
                i.FirstAttemptCorrect == true, i.At)))
            .Concat(spoken.Select(e => new Asked(e.WordId, 1, e.Passed ? 0 : 1, e.Passed, e.CreatedAt)))
            .ToLookup(a => a.WordId);

        var history = (await db.WordReinforcements.AsNoTracking()
            .Where(h => h.UserId == userId)
            .Select(h => new { h.WordId, h.CooldownUntil, h.FirstAnswerCorrect, h.PresentedAt })
            .ToListAsync(ct)).ToLookup(h => h.WordId);

        var recent = now.AddDays(-settings.RecentDays);
        return words.Select(w =>
        {
            var a = asked[w.Id].ToList();
            var h = history[w.Id].ToList();
            return new WordEvidence(
                w.Id, w.AddedAt,
                Attempts: a.Sum(x => x.Attempts),
                Incorrect: a.Sum(x => x.Wrong),
                FirstAttempts: a.Count,
                FirstCorrect: a.Count(x => x.FirstRight),
                RecentIncorrect: a.Where(x => x.At >= recent).Sum(x => x.Wrong),
                Retries: a.Sum(x => x.Attempts - 1),
                LastRecalledAt: a.Where(x => x.FirstRight).Select(x => (DateTimeOffset?)x.At).Max(),
                LastReinforcedCorrect: h.Where(x => x.FirstAnswerCorrect is not null)
                    .OrderByDescending(x => x.PresentedAt).FirstOrDefault()?.FirstAnswerCorrect,
                CooldownUntil: h.Select(x => (DateTimeOffset?)x.CooldownUntil).Max());
        }).ToList();
    }

    /// <summary>How many of an item's attempts were wrong.</summary>
    /// <remarks>
    /// An item keeps its count and its last answer, not each one. It leaves the
    /// queue by being answered right, or by running out of tries — and only the
    /// last try of three can be either, which its stored answer settles.
    /// </remarks>
    private static int Wrong(int attempts, bool? firstRight, bool cleared, bool lastWasRight)
    {
        if (firstRight == true) return 0;
        if (!cleared) return attempts;
        return attempts < MostTries || lastWasRight ? attempts - 1 : attempts;
    }

    /// <summary>The documented default of <c>MaxAttemptsPerItem</c>.</summary>
    private static int MostTries => WordOsConfiguration.Default.MaxAttemptsPerItem;
}
