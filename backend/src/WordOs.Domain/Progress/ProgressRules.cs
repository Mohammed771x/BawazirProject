namespace WordOs.Domain.Progress;

/// <summary>
/// Days in a row on which the learner finished something.
/// </summary>
/// <param name="Current">
/// The run that is still alive. Today not being done yet does not end it: the
/// day is not over. Yesterday missed does.
/// </param>
public readonly record struct LearningStreak(int Current, int Longest, bool LearnedToday)
{
    public static LearningStreak Of(IEnumerable<DateOnly> learningDays, DateOnly today)
    {
        var days = learningDays.Where(d => d <= today).ToHashSet();
        var longest = 0;
        var run = 0;
        DateOnly? last = null;
        foreach (var day in days.Order())
        {
            run = last == day.AddDays(-1) ? run + 1 : 1;
            longest = Math.Max(longest, run);
            last = day;
        }

        var alive = last is { } l && l >= today.AddDays(-1);
        return new LearningStreak(alive ? run : 0, longest, days.Contains(today));
    }
}

public enum ProgressVerdict
{
    Up,
    Down,
    Same,

    /// <summary>The two weeks cannot be compared; <see cref="NotEnoughReason"/> says why.</summary>
    NotEnough,
}

public enum NotEnoughReason
{
    /// <summary>The week is too young for its figures to mean anything.</summary>
    WeekJustStarted,

    /// <summary>The learner was not here for the whole of last week.</summary>
    NoPreviousWeek,

    /// <summary>Too little was finished in the same part of last week.</summary>
    PreviousWeekQuiet,

    /// <summary>Too few answers on one side for an accuracy to be believed.</summary>
    FewAnswers,
}

/// <summary>This week against the same part of last week, for one figure.</summary>
public sealed record WeekComparison(
    string Metric, double? Current, double? Previous, ProgressVerdict Verdict, NotEnoughReason? Reason)
{
    /// <param name="flat">A difference no larger than this reads as the same.</param>
    public static WeekComparison Between(string metric, double current, double previous, double flat, NotEnoughReason? blocked) =>
        blocked is { } why
            ? new(metric, null, null, ProgressVerdict.NotEnough, why)
            : new(metric, current, previous,
                Math.Abs(current - previous) <= flat ? ProgressVerdict.Same
                : current > previous ? ProgressVerdict.Up : ProgressVerdict.Down, null);
}

/// <summary>
/// A badge family, how far along it the learner is, and what comes next.
/// </summary>
/// <remarks>
/// Every value fed in only ever grows, so a badge once shown is never taken
/// back: not by a missed day, and not by deleting a word.
/// </remarks>
public sealed record Milestone(string Key, int Value, int? Earned, int? Next)
{
    public static Milestone Of(string key, int value, IEnumerable<int> steps)
    {
        var ladder = steps.Where(s => s > 0).Distinct().Order().ToList();
        return new Milestone(key, value,
            ladder.Where(s => s <= value).Select(s => (int?)s).LastOrDefault(),
            ladder.Where(s => s > value).Select(s => (int?)s).FirstOrDefault());
    }
}
