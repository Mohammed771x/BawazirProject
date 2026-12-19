namespace WordOs.Domain.Missions;

/// <summary>
/// What a learner's own history says about one word.
/// </summary>
/// <param name="Attempts">Every answer ever given about it, any skill, any review.</param>
/// <param name="Incorrect">How many of those were wrong.</param>
/// <param name="FirstAttempts">Times it was asked afresh.</param>
/// <param name="FirstCorrect">Of those, right the first time.</param>
/// <param name="RecentIncorrect">Wrong answers inside the recent window.</param>
/// <param name="Retries">Answers that were a second or later try.</param>
/// <param name="LastRecalledAt">The last time it was right first time.</param>
/// <param name="LastReinforcedCorrect">How the last reinforcement of it went.</param>
/// <param name="CooldownUntil">When it may be reinforced again; null if it never was.</param>
public sealed record WordEvidence(
    Guid WordId,
    DateTimeOffset AddedAt,
    int Attempts,
    int Incorrect,
    int FirstAttempts,
    int FirstCorrect,
    int RecentIncorrect,
    int Retries,
    DateTimeOffset? LastRecalledAt,
    bool? LastReinforcedCorrect,
    DateTimeOffset? CooldownUntil)
{
    public double Accuracy => Attempts == 0 ? 1 : (double)(Attempts - Incorrect) / Attempts;
    public double FirstAttemptAccuracy => FirstAttempts == 0 ? 1 : (double)FirstCorrect / FirstAttempts;
}

public sealed record ScoredWord(WordEvidence Evidence, double Score);

/// <param name="Selected">What to practise now, hardest first.</param>
/// <param name="Difficult">Every word that qualified, before the cooldown.</param>
/// <param name="CoolingDown">Difficult words left out because they were used recently.</param>
public sealed record ReinforcementSelection(
    IReadOnlyList<ScoredWord> Selected, int Difficult, int CoolingDown);

/// <summary>
/// Which words are worth going over when nothing is officially due.
/// </summary>
/// <remarks>
/// Pure, and deterministic: the same history gives the same ten words, which is
/// what makes the list a judgement about the learner rather than a lottery.
/// Active and in-progress words compete on the same scale — a mastered word
/// missed ten times on the way is as worth meeting again as one still in the
/// pipeline (ADR-145).
/// </remarks>
public static class ReinforcementPolicy
{
    /// <summary>Whether this word's history says it needs help.</summary>
    public static bool IsDifficult(WordEvidence e, DailyMissionSettings s) =>
        e.Attempts >= s.MinAttemptHistory
        && e.Incorrect > 0
        && (e.Incorrect >= s.MinIncorrectAttempts
            || e.RecentIncorrect >= s.MinRecentMistakes
            || e.FirstAttemptAccuracy < s.LowAccuracy
            || e.Accuracy < s.LowAccuracy);

    /// <summary>The Review Priority Score, 0–100.</summary>
    /// <remarks>
    /// Seven signals, each brought to 0–1 and weighted by configuration. A
    /// count saturates — at ten wrong answers, five recent ones, five retries —
    /// because past that a word is simply "very hard" and should not outweigh
    /// everything else by being harder still.
    /// </remarks>
    public static double Score(WordEvidence e, DailyMissionSettings s, DateTimeOffset now)
    {
        var w = s.Weights;
        var sinceRecall = (now - (e.LastRecalledAt ?? e.AddedAt)).TotalDays;
        var signals = new[]
        {
            (w.IncorrectAttempts, Math.Min(1, e.Incorrect / 10.0)),
            (w.FirstAttemptAccuracy, 1 - e.FirstAttemptAccuracy),
            (w.OverallAccuracy, 1 - e.Accuracy),
            (w.RecentMistakes, Math.Min(1, e.RecentIncorrect / 5.0)),
            (w.Retries, Math.Min(1, e.Retries / 5.0)),
            (w.PreviousReview, e.LastReinforcedCorrect == false ? 1 : 0),
            (w.TimeSinceRecall, Math.Clamp(sinceRecall / 30, 0, 1)),
        };

        var total = signals.Sum(x => Math.Max(0, x.Item1));
        return total <= 0 ? 0 : 100 * signals.Sum(x => Math.Max(0, x.Item1) * x.Item2) / total;
    }

    /// <summary>
    /// The hardest words that were not used recently.
    /// </summary>
    /// <remarks>
    /// A word in its cooldown is left out even when that leaves fewer than were
    /// asked for: a short new list is a better lesson than yesterday's again.
    /// </remarks>
    public static ReinforcementSelection Select(
        IEnumerable<WordEvidence> words, DailyMissionSettings s, DateTimeOffset now)
    {
        var difficult = words.Where(e => IsDifficult(e, s)).ToList();
        var free = s.PreventRepeats
            ? difficult.Where(e => e.CooldownUntil is null || e.CooldownUntil <= now).ToList()
            : difficult;

        return new ReinforcementSelection(
            free.Select(e => new ScoredWord(e, Score(e, s, now)))
                .OrderByDescending(x => x.Score)
                .ThenByDescending(x => x.Evidence.Incorrect)
                .ThenBy(x => x.Evidence.AddedAt)
                .ThenBy(x => x.Evidence.WordId)
                .Take(s.ReinforcementWords)
                .ToList(),
            difficult.Count,
            difficult.Count - free.Count);
    }
}
