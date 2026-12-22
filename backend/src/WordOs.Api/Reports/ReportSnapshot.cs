using WordOs.Api.Progress;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Progress;

namespace WordOs.Api.Reports;

public sealed record SkillResult(string Skill, int Attempts, int FirstAttempts,
    double? FirstAttemptAccuracy, double? OverallAccuracy, double? RetryRate);

public sealed record ReviewResult(int Words, int Correct, int Incorrect,
    double? FirstAttemptAccuracy, double? OverallAccuracy);

public sealed record WeeklyFigures(
    int Added, int Practiced, int CompletedAllSkills, int Activated, int Active,
    int LearningDays, int Sessions, int Practice, int SkillsCompleted, long? DurationMs,
    IReadOnlyList<DateOnly> LearnedDates, int Missions, int MissionsCompleted, double? MissionRate,
    IReadOnlyList<SkillResult> Skills, ReviewResult Review);

public sealed record Change(string Metric, int Current, int Previous, string Direction);

public sealed record ReportSnapshot(
    int Version, string TimeZone, DateTimeOffset From, DateTimeOffset Until,
    WeeklyFigures Stats, int GoalDays, bool GoalMet, IReadOnlyList<Change> Changes, string Message)
{
    public static ReportSnapshot Create(ReportWeek week, WeeklyFigures stats, WeeklyFigures? previous,
        int goal, StudentProgressOptions thresholds)
    {
        var changes = new List<Change>();
        void Compare(string metric, int current, int last, double flat = 0)
        {
            var comparison = WeekComparison.Between(metric, current, last, flat, null);
            changes.Add(new(metric, current, last, comparison.Verdict.ToWire()));
        }

        if (previous != null)
        {
            // Counts can show a start from zero without claiming a percentage gain.
            Compare(StudentProgressService.LearningDays, stats.LearningDays, previous.LearningDays);
            Compare(StudentProgressService.WordsActivated, stats.Activated, previous.Activated);
            Compare(StudentProgressService.SkillsCompleted, stats.SkillsCompleted, previous.SkillsCompleted);
            foreach (var skill in stats.Skills)
            {
                var before = previous.Skills.FirstOrDefault(s => s.Skill == skill.Skill);
                if (before?.FirstAttemptAccuracy is not > 0 || skill.FirstAttemptAccuracy is not { } accuracy
                    || Math.Min(before.FirstAttempts, skill.FirstAttempts) < thresholds.MinimumAnswers) continue;
                Compare(skill.Skill, (int)Math.Round(100 * accuracy),
                    (int)Math.Round(100 * before.FirstAttemptAccuracy.Value), 100 * thresholds.FlatAccuracy);
            }
        }

        var message = stats.LearningDays >= goal ? "GOAL"
            : stats.Activated > 0 ? "ACTIVATED"
            : stats.Practiced > 0 ? "PRACTICED"
            : stats.Added > 0 ? "ADDED"
            : stats.LearningDays > 0 ? "LEARNED" : "START";
        return new(1, week.Zone.Id, week.From, week.Until, stats, goal, stats.LearningDays >= goal, changes, message);
    }

    public static double? Share(int n, int total) => total > 0 ? (double)n / total : null;

    // The event log identifies the instant of each submission, even across midnight.
    // Speaking is judged once per word, never per unscored conversation turn.
    public static SkillResult Skill(SkillType skill, IEnumerable<AnalyticsEvent> events)
    {
        var name = skill == SkillType.Speaking ? AnalyticsEventNames.SpeakingWordEvaluated
            : AnalyticsEventNames.SkillAttemptSubmitted;
        var attempts = events.Where(e => e.Name == name && e.Skill == skill
            && e.Attempt > 0 && e.Result is "pass" or "fail").ToList();
        var first = attempts.Where(e => e.Attempt == 1).ToList();
        return new(skill.ToWire(), attempts.Count, first.Count,
            Share(first.Count(e => e.Result == "pass"), first.Count),
            Share(attempts.Count(e => e.Result == "pass"), attempts.Count),
            Share(attempts.Count - first.Count, attempts.Count));
    }

    public static ReviewResult Review(IEnumerable<AnalyticsEvent> answers)
    {
        var scored = answers.Where(e => e.Result is "pass" or "fail").ToList();
        var first = scored.Where(e => e.Attempt == 1).ToList();
        var correct = scored.Count(e => e.Result == "pass");
        return new(scored.Where(e => e.WordId != null).Select(e => e.WordId).Distinct().Count(),
            correct, scored.Count - correct, Share(first.Count(e => e.Result == "pass"), first.Count),
            Share(correct, scored.Count));
    }
}
