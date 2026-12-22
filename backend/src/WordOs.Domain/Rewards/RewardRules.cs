namespace WordOs.Domain.Rewards;

/// <summary>
/// What an achievement, a shield or an avatar stage can ask for.
/// </summary>
/// <remarks>
/// A closed list, because each one is something the backend proves from its own
/// records and never something a phone reports. A new achievement over any of
/// these is a row in the admin site. Only a new <i>kind of evidence</i> needs
/// code, and then it is one entry here and one list in the fact reader.
/// </remarks>
public enum RewardMetric
{
    /// <summary>Words the learner has now. One they deleted is not in it, so adding and deleting earns nothing.</summary>
    WordsAdded,

    /// <summary>Words they have that passed all five skills.</summary>
    ActiveWords,

    /// <summary>Official skill passes, over every word and skill.</summary>
    SkillsCompleted,
    ReadingPassed,
    ListeningPassed,
    SpeakingPassed,
    SpellingPassed,
    WritingPassed,

    /// <summary>Days with something finished (ADR-148). Opening the app is not one.</summary>
    LearningDays,

    /// <summary>Saturday weeks with enough learning days in them.</summary>
    ConsistentWeeks,

    /// <summary>Consistent weeks that also closed with the weekly challenge or the film's questions.</summary>
    WeeklyCycles,

    DailyMissions,
    WeeklyReviews,

    /// <summary>Films watched and their questions finished.</summary>
    FilmsCompleted,

    /// <summary>The first Active word, within the threshold's number of days of joining. Reached or missed, never counted.</summary>
    FirstActiveWithinDays,
}

public enum AchievementCategory
{
    WordCollection,
    ActiveVocabulary,
    SkillMastery,
    Consistency,
    Special,
}

/// <summary>What XP is given for. The wire names are in the learner's history, so they are never renamed.</summary>
public enum XpReason
{
    SkillPassed,
    WordActivated,
    DailyMission,
    WeeklyReview,
    WeeklyFilm,
    ConsistentWeek,

    // Milestones: the points are the achievement's or the rank's own.
    Achievement,
    Shield,
    Avatar,
}

/// <summary>The two ladders a learner climbs.</summary>
public enum RewardTrack
{
    Shield,
    Avatar,
}

/// <summary>
/// Everything a learner has done that can earn something, as instants.
/// </summary>
/// <remarks>
/// Instants and not counts, so that one list answers "how many", "when was the
/// tenth" and "how many during the campaign". Built from the pipeline's own
/// records and read only.
/// </remarks>
public sealed class RewardFacts
{
    private readonly Dictionary<RewardMetric, List<DateTimeOffset>> _times;

    public RewardFacts(
        DateTimeOffset joinedAt, DateTimeOffset now, IReadOnlyDictionary<RewardMetric, IEnumerable<DateTimeOffset>> times)
    {
        (JoinedAt, Now) = (joinedAt, now);
        _times = times.ToDictionary(t => t.Key, t => t.Value.Order().ToList());
    }

    public DateTimeOffset JoinedAt { get; }

    public DateTimeOffset Now { get; }

    public IReadOnlyList<DateTimeOffset> Times(RewardMetric metric) => _times.GetValueOrDefault(metric) ?? [];

    public int Count(RewardMetric metric) => Times(metric).Count;

    /// <summary>How a learner stands against one demand.</summary>
    /// <param name="from">Only what happened from here on, for a time-limited reward.</param>
    /// <param name="to">And before here.</param>
    public Standing Against(RewardMetric metric, int threshold, DateTimeOffset? from = null, DateTimeOffset? to = null)
    {
        if (metric == RewardMetric.FirstActiveWithinDays)
        {
            var deadline = JoinedAt.AddDays(threshold);
            DateTimeOffset? first = Times(RewardMetric.ActiveWords) is [var t, ..] ? t : null;
            return first is { } at && at <= deadline
                ? new Standing(1, 1, at, Possible: true)
                : new Standing(0, 1, null, Possible: first is null && Now <= deadline);
        }

        IReadOnlyList<DateTimeOffset> times = from is null && to is null
            ? Times(metric)
            : Times(metric).Where(t => (from is null || t >= from) && (to is null || t < to)).ToList();
        var target = Math.Max(1, threshold);
        var met = times.Count >= target;
        return new Standing(times.Count, target, met ? times[target - 1] : null, Possible: met || to is null || Now < to);
    }
}

/// <param name="ReachedAt">When the demand was met, or null while it is not.</param>
/// <param name="Possible">False once it can never be met: a deadline has passed.</param>
public readonly record struct Standing(int Value, int Target, DateTimeOffset? ReachedAt, bool Possible)
{
    public bool Met => ReachedAt is not null;

    public int Remaining => Math.Max(0, Target - Value);

    public double Share => Math.Min(1, (double)Value / Target);
}

/// <summary>One demand of a shield or an avatar stage.</summary>
public sealed record Requirement(RewardMetric Metric, int Target);

/// <summary>A shield, or a stage of the avatar.</summary>
/// <param name="Look">
/// Which drawing the app uses, 1 to 5. A rank added later may reuse one, so it
/// needs no new app: only a name, a colour and what it asks for.
/// </param>
/// <param name="Color"><c>#RRGGBB</c>.</param>
public sealed record RewardRank(
    string Key, string NameAr, string NameEn, int Look, string Color, bool Active, int Xp, Requirement[] Requirements)
{
    /// <summary>When the last of its demands was met; null while any is not. With none, from the start.</summary>
    public DateTimeOffset? ReachedAt(RewardFacts facts)
    {
        var at = facts.JoinedAt;
        foreach (var r in Requirements)
        {
            if (facts.Against(r.Metric, r.Target).ReachedAt is not { } met) return null;
            if (met > at) at = met;
        }
        return at;
    }
}

/// <summary>
/// The ranks of one ladder this learner has climbed to now.
/// </summary>
public static class RewardLadder
{
    /// <summary>
    /// Every active rank reached in order, stopping at the first that is not.
    /// </summary>
    public static IEnumerable<(RewardRank Rank, DateTimeOffset At)> Climb(IEnumerable<RewardRank> ranks, RewardFacts facts)
    {
        foreach (var rank in ranks.Where(r => r.Active))
        {
            if (rank.ReachedAt(facts) is not { } at) yield break;
            yield return (rank, at);
        }
    }

    /// <summary>
    /// Where the learner stands: the highest rank they ever reached, and the
    /// next one up.
    /// </summary>
    /// <remarks>
    /// What was reached is remembered and not worked out again. A shield is
    /// never taken back: not by deleting a word, and not by the team asking for
    /// more afterwards.
    /// </remarks>
    public static (RewardRank? Current, RewardRank? Next) Position(IEnumerable<RewardRank> ranks, IReadOnlySet<string> reached)
    {
        var ladder = ranks.Where(r => r.Active).ToList();
        var top = ladder.FindLastIndex(r => reached.Contains(r.Key));
        return (top < 0 ? null : ladder[top], ladder.ElementAtOrDefault(top + 1));
    }
}
