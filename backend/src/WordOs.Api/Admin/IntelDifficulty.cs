using System.Text.Json;
using WordOs.Api.Endpoints;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using static WordOs.Domain.Analytics.AnalyticsEventNames;

namespace WordOs.Api.Admin;

public sealed record DifficultyFilter(string? ExerciseType = null, string? Template = null,
    string? EvaluationVersion = null, string? Version = null, string? Level = null);

public sealed record DifficultyRow(
    string Skill, string? ExerciseType, string? Template, string? EvaluationVersion,
    int Learners, int Started, int Completed, int Passed, int Abandoned, int Retried,
    int Attempts, int FirstAttempts, int Timed, int EvaluationErrors, int ErrorActivities, bool RepeatedEvaluationErrors,
    double? FirstAttemptAccuracy, double? OverallAccuracy, double? FailureRate, double? PassRate,
    double? RetryRate, double? AbandonmentRate, double? AverageResponseMs, int NormalMs,
    double? AverageAttemptsPerCompletion, double? AverageAttemptsPerWord,
    double? AverageRecoveryHours, int RecoveredWords,
    double? Index, string[] Insufficient, string[] Flags);

public sealed record DifficultyReport(object Period, DifficultyOptions Settings, int AbandonAfterHours,
    string[] Types, string[] Templates, string[] Evaluators, string[] Versions,
    DifficultyRow[] Skills, string[] Ranking, DifficultyRow[] Exercises);

/// <summary>
/// Activity denominators follow the opening, even if the exercise was later deleted.
/// Filtered answers retain their parent activity's outcome. See ADR-150.
/// </summary>
public static class IntelDifficulty
{
    private const string Unknown = DifficultyEvidence.Unknown;
    private sealed record Activity(Guid Id, Guid User, SkillType Skill, string Level, bool Completed,
        bool Passed, bool Abandoned, bool RetriedWord, int[] WordAttempts, double[] RecoveryHours);
    private sealed record Evidence(Activity Activity, string Type, string Template, string Evaluator,
        string Version, bool? Right = null, int? Attempt = null, int? Ms = null, bool Error = false);

    private sealed record Dimensions(bool Practice = false, int? Words = null, string? StudentLevel = null,
        string? ItemType = null, string? ExerciseTemplate = null, string? EvaluationVersion = null)
    {
        public static Dimensions Read(AnalyticsEvent? e)
        {
            if (e?.PropsJson is not { } json) return new();
            try { return JsonSerializer.Deserialize<Dimensions>(json, JsonSerializerOptions.Web) ?? new(); }
            catch (JsonException) { return new(); }
        }
    }

    public static DifficultyReport Build(IntelScope scope, DifficultyFilter filter)
    {
        // A measure can also be requested via the global metric dictionary.
        // Apply level and app version at the exercise, even on that path.
        if (scope.Filter.Version != null || scope.Filter.Level != null)
        {
            filter = filter with { Version = filter.Version ?? scope.Filter.Version, Level = filter.Level ?? scope.Filter.Level };
            scope = new IntelScope(scope.Data, scope.Filter with { Version = null, Level = null });
        }
        var options = scope.Data.Options.Difficulty;
        var evidence = Collect(scope).ToList();
        static bool Match(string? want, string actual) => string.IsNullOrWhiteSpace(want)
            || string.Equals(want.Trim(), actual, StringComparison.OrdinalIgnoreCase);
        string[] Values(Func<Evidence, string> field) =>
            evidence.Select(field).Distinct().Order(StringComparer.Ordinal).ToArray();
        var selected = evidence.Where(e => Match(filter.ExerciseType, e.Type)
            && Match(filter.Template, e.Template) && Match(filter.EvaluationVersion, e.Evaluator)
            && Match(filter.Version, e.Version)
            && (string.IsNullOrWhiteSpace(filter.Level)
                || e.Activity.Level.StartsWith(filter.Level.Trim(), StringComparison.OrdinalIgnoreCase))).ToList();
        var skills = IntelMetrics.Skills.Where(s => scope.Skill == null || s == scope.Skill)
            .Select(s => Summarize(s, selected.Where(e => e.Activity.Skill == s).ToList(), options)).ToArray();
        var exercises = selected.GroupBy(e => (e.Activity.Skill, e.Type, e.Template, e.Evaluator))
            .Select(g => Summarize(g.Key.Skill, g.ToList(), options) with
            {
                ExerciseType = g.Key.Type, Template = g.Key.Template, EvaluationVersion = g.Key.Evaluator,
            })
            .OrderByDescending(r => r.Flags.Length).ThenByDescending(r => r.Index)
            .ThenByDescending(r => r.EvaluationErrors).ThenByDescending(r => r.Attempts).ThenBy(r => r.Skill).ThenBy(r => r.ExerciseType).ToArray();
        return new(AdminIntelEndpoints.PeriodOf(scope), options, scope.Data.Options.AbandonAfterHours, Values(e => e.Type), Values(e => e.Template),
            Values(e => e.Evaluator), Values(e => e.Version), skills,
            skills.Where(s => s.Index.HasValue).OrderByDescending(s => s.Index).Select(s => s.Skill).ToArray(),
            exercises);
    }

    private static IEnumerable<Evidence> Collect(IntelScope scope)
    {
        var sessions = scope.Sessions.ToDictionary(s => s.Id);
        var events = scope.Events.Where(e => e.Source == AnalyticsSource.Server && e.SessionId != null
            && e.Skill != null && (scope.Skill == null || scope.Skill == e.Skill)
            && e.Name is PracticeStarted or LearningSessionStarted or LearningSessionEnded or SessionAbandoned
                or SkillAttemptSubmitted or SkillRetryStarted or SkillPassed or SkillFailed
                or SpeakingWordEvaluated or SkillEvaluationFailed).ToList();
        // Only a prior failed decision on the same word and skill starts a recovery interval.
        var fallbacks = events.Where(e => e.Name == SpeakingWordEvaluated
                && IntelMetrics.Prop<bool?>(e, "evaluationFailed") == true)
            .Select(e => e.SessionId).ToHashSet();
        var failedAt = events.Where(e => e.Name == SkillFailed && e.WordId != null && !fallbacks.Contains(e.SessionId))
            .GroupBy(e => (e.UserId, e.WordId, e.Skill))
            .ToDictionary(g => g.Key, g => g.Min(e => e.OccurredAt));

        foreach (var group in events.GroupBy(e => (e.UserId, Id: e.SessionId!.Value, Skill: e.Skill!.Value)))
        {
            var (user, id, skill) = group.Key;
            var session = sessions.GetValueOrDefault(id);
            var opened = group.FirstOrDefault(e => e.Name == PracticeStarted);
            var start = opened ?? group.FirstOrDefault(e => e.Name == LearningSessionStarted);
            var when = opened?.OccurredAt ?? session?.StartedAt ?? start?.OccurredAt;
            if (when == null || !scope.Period.Contains(when.Value) || session?.IsPractice == true) continue;
            var opening = Dimensions.Read(start);
            if (opening.Practice) continue;
            // A claimed row without built content never reached the learner.
            if (start == null && !group.Any(e => e.Name == SkillAttemptSubmitted)) continue;
            var ended = group.FirstOrDefault(e => e.Name == LearningSessionEnded);
            var outcome = ended == null ? null : IntelMetrics.Prop<string>(ended, "outcome");
            var complete = session?.IsComplete == true || outcome == "completed";
            var abandoned = !complete && (group.Any(e => e.Name == SessionAbandoned)
                || outcome is "abandoned" or "replaced"
                || scope.Data.Now - group.Max(e => e.OccurredAt) > TimeSpan.FromHours(scope.Data.Options.AbandonAfterHours));
            var decisions = group.Where(e => e.Name is SkillPassed or SkillFailed && e.WordId != null).ToList();
            var expected = opening.Words ?? session?.WordIds.Count ?? 0;
            var speaking = skill == SkillType.Speaking;
            var evaluator = Dimensions.Read(group.FirstOrDefault(e => e.Name == SpeakingWordEvaluated)).EvaluationVersion;
            var fallback = speaking && fallbacks.Contains(id);
            var successes = decisions.Where(e => e.Name == SkillPassed && !fallback).ToList();
            var recovery = successes.Select(e => failedAt.TryGetValue((user, e.WordId, e.Skill), out var fail)
                    && fail < e.OccurredAt ? (e.OccurredAt - fail).TotalHours : (double?)null)
                .OfType<double>().ToArray();
            var level = opening.StudentLevel ?? Unknown;
            var activity = new Activity(id, user, skill, level, complete,
                complete && expected > 0 && successes.Select(e => e.WordId).Distinct().Count() == expected
                    && successes.Count == decisions.Count, abandoned,
                group.Any(e => e.Name == SkillRetryStarted) || decisions.Any(e => e.Attempt > 1),
                successes.Where(e => e.Attempt > 0).Select(e => e.Attempt!.Value).ToArray(), recovery);

            var rows = group.Where(e => e.Name is SkillAttemptSubmitted or SpeakingWordEvaluated
                or SkillEvaluationFailed).ToList();
            if (rows.Count == 0 && start != null) rows.Add(start);
            foreach (var e in rows)
            {
                var dimensions = e == start ? opening : Dimensions.Read(e);
                var type = speaking ? DifficultyEvidence.Conversation : dimensions.ItemType ?? opening.ItemType ?? Unknown;
                var template = dimensions.ExerciseTemplate ?? opening.ExerciseTemplate
                    ?? (session == null ? Unknown : DifficultyEvidence.Template(session, null));
                var error = e.Name == SkillEvaluationFailed;
                // Turns supply time only. A word decision supplies accuracy only.
                var scored = (speaking ? e.Name == SpeakingWordEvaluated && !fallback : e.Name == SkillAttemptSubmitted)
                    && e.Attempt > 0 && e.Result is "pass" or "fail";
                var evaluation = (speaking && !error ? evaluator : dimensions.EvaluationVersion) ?? Unknown;
                var ms = e.Name == SkillAttemptSubmitted && e.DurationMs is > 0
                    && e.DurationMs <= scope.Data.Options.Difficulty.MaxResponseMs ? e.DurationMs : null;
                yield return new(activity, type, template, evaluation, e.AppVersion ?? Unknown,
                    scored ? e.Result == "pass" : null, scored ? e.Attempt : null, ms, error);
            }
        }
    }

    private static DifficultyRow Summarize(SkillType skill, List<Evidence> rows, DifficultyOptions o)
    {
        var activities = rows.Select(r => r.Activity).DistinctBy(a => a.Id).ToList();
        var answered = rows.Where(r => r.Right.HasValue).ToList();
        var first = answered.Where(r => r.Attempt == 1).ToList();
        var timed = rows.Where(r => r.Ms.HasValue).ToList();
        var learners = activities.Select(a => a.User).Distinct().Count();
        var started = activities.Count;
        var passed = activities.Count(a => a.Passed);
        var abandoned = activities.Count(a => a.Abandoned);
        var retried = rows.Where(r => r.Activity.RetriedWord || r.Attempt > 1).Select(r => r.Activity.Id).Distinct().Count();
        var errors = rows.Where(r => r.Error).ToList();
        var errorActivities = errors.Select(e => e.Activity.Id).Distinct().Count();
        var recovered = activities.SelectMany(a => a.RecoveryHours).ToList();
        var normal = o.NormalMs[skill.ToWire()];
        var firstRate = IntelMetrics.Ratio(first.Count(r => r.Right == true), first.Count);
        var overall = IntelMetrics.Ratio(answered.Count(r => r.Right == true), answered.Count);
        var retry = IntelMetrics.Ratio(retried, started);
        var abandon = IntelMetrics.Ratio(abandoned, started);
        var time = timed.Average(r => r.Ms);
        var failure = IntelMetrics.Ratio(answered.Count(r => r.Right == false), answered.Count);
        var insufficient = new List<string>();
        if (answered.Count < o.MinimumAttempts) insufficient.Add("attempts");
        if (learners < o.MinimumLearners) insufficient.Add("learners");
        if (started < o.MinimumActivities) insufficient.Add("activities");
        if (o.FirstWeight > 0 && first.Count < o.MinimumFirst) insufficient.Add("first");
        if (o.TimeWeight > 0 && timed.Count < o.MinimumTimed) insufficient.Add("time");

        double? index = null;
        var flags = new List<string>();
        if (insufficient.Count == 0)
        {
            var timePenalty = Math.Clamp((time ?? normal) / normal - 1, 0, 1);
            index = Math.Round(o.FirstWeight * (1 - firstRate.GetValueOrDefault())
                + o.RetryWeight * retry!.Value + o.AbandonWeight * abandon!.Value
                + o.TimeWeight * timePenalty, 1);
            if (failure >= o.HighFailure) flags.Add("failure");
            if (retry >= o.HighRetry) flags.Add("retry");
            if (abandon >= o.HighAbandonment) flags.Add("abandonment");
            if (timed.Count >= o.MinimumTimed && time >= normal * o.SlowMultiple) flags.Add("slow");
            if (errors.Count >= o.RepeatedErrors) flags.Add("evaluation");
        }

        return new(skill.ToWire(), null, null, null, learners, started, activities.Count(a => a.Completed),
            passed, abandoned, retried, answered.Count, first.Count, timed.Count, errors.Count, errorActivities, errors.Count >= o.RepeatedErrors,
            firstRate, overall, failure, IntelMetrics.Ratio(passed, started), retry, abandon, time, normal,
            answered.Where(e => e.Activity.Passed).GroupBy(e => e.Activity.Id).Average(g => (double?)g.Count()),
            activities.SelectMany(a => a.WordAttempts).Average(n => (double?)n),
            recovered.Average(h => (double?)h), recovered.Count, index, insufficient.ToArray(), flags.ToArray());
    }
}
