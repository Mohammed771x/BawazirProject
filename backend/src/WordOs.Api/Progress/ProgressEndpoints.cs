using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using WordOs.Api.Endpoints;
using WordOs.Domain.Common;
using WordOs.Domain.Progress;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Progress;

// ── The page, as the phone draws it ──────────────────────────────────────────
//
// A share that cannot be computed is null and never zero: "no questions yet"
// and "every answer wrong" are different news.

/// <param name="NextReadyAt">When the first waiting word opens, while none is open now.</param>
public sealed record VocabularyProgress(
    int Added, int InProgress, int Active, int Archived, int AwaitingPractice, DateTimeOffset? NextReadyAt);

/// <param name="Eligible">Words whose turn at this skill has come: passed it, or are at it now.</param>
/// <param name="Pending">Eligible and not passed: <c>ReadyNow + OpensLater</c>.</param>
/// <param name="NotReached">Words still at an earlier skill. In no denominator here.</param>
/// <param name="WordsJudged">What <c>SuccessRate</c> is a share of. A word tried twice is judged twice.</param>
/// <param name="AccuracyReady">Enough answers for the accuracies to mean something. One wrong answer is not "0%".</param>
public sealed record SkillProgress(
    string Skill, int Eligible, int Completed, int Pending, int ReadyNow, int OpensLater, int NotReached,
    DateTimeOffset? NextOpensAt, int Questions, int Answers, int WordsJudged,
    double? FirstAttemptAccuracy, double? OverallAccuracy, double? SuccessRate, double? RetryRate,
    bool AccuracyReady, bool SuccessReady);

public sealed record DayProgress(string Date, bool Today, bool Future, bool Learned, int Sessions, int Practice);

/// <param name="LearningMinutes">Null when exercises were finished and none of their times is known.</param>
public sealed record WeekProgress(
    string From, string To, int LearningDays, int Sessions, int Practice, int SkillsCompleted, int WordsAdded,
    int WordsActivated, double? LearningMinutes, IReadOnlyList<DayProgress> Days);

public sealed record ProgressTotals(int Sessions, int LearningDays, double? LearningMinutes);

public sealed record Consistency(
    int CurrentStreak, int LongestStreak, bool LearnedToday, int LearningDaysThisWeek, int GoalDays, bool GoalChosen, bool GoalMet);

/// <param name="Stage"><c>NEW_WORD</c>, <c>MEANING_SELECTED</c>, <c>SKILL</c> or <c>ACTIVE</c>.</param>
/// <param name="Passed">Words that have been through it.</param>
/// <param name="Here">Words at it now.</param>
public sealed record JourneyStage(string Stage, string? Skill, int Passed, int Here);

public sealed record SkillPoint(string Skill, int WordsJudged, double? SuccessRate);

public sealed record WeekPoint(
    string WeekStart, bool Current, int LearningDays, int WordsActivated, int Answers, double? Accuracy,
    IReadOnlyList<SkillPoint> Skills);

/// <param name="SkillsReady">The skills with enough weeks to draw.</param>
public sealed record ProgressTrends(
    IReadOnlyList<WeekPoint> Weeks, bool AccuracyReady, bool CountsReady, IReadOnlyList<string> SkillsReady);

public sealed record StudentProgress(
    DateTimeOffset GeneratedAt, string Today, VocabularyProgress Vocabulary, IReadOnlyList<SkillProgress> Skills,
    WeekProgress Week, ProgressTotals Totals, Consistency Consistency, IReadOnlyList<JourneyStage> Journey,
    IReadOnlyList<WeekComparison> Comparison, ProgressTrends Trends, IReadOnlyList<Milestone> Badges)
{
    public object ToWire() => new
    {
        GeneratedAt, Today, Vocabulary, Skills, Week, Totals, Consistency, Journey, Trends, Badges,
        Comparison = Comparison.Select(c => new
        {
            c.Metric, c.Current, c.Previous, Verdict = c.Verdict.ToWire(), Reason = c.Reason?.ToWire(),
        }),
    };
}

/// <summary>The learner's own progress (ADR-148). Scoped to the token, like everything a learner reads.</summary>
public static class ProgressEndpoints
{
    public sealed record WeeklyGoalRequest([property: Range(1, 7)] int Days);

    public static IEndpointRouteBuilder MapProgressEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/progress").WithTags("Progress").RequireAuthorization();
        group.MapGet("", GetAsync);
        group.MapPut("/goal", SetGoalAsync);
        return app;
    }

    private static async Task<IResult> GetAsync(
        ClaimsPrincipal principal, StudentProgressService progress, CancellationToken ct) =>
        principal.UserId() is { } userId && await progress.ReadAsync(userId, ct) is { } page
            ? Results.Ok(page.ToWire())
            : Results.Unauthorized();

    private static async Task<IResult> SetGoalAsync(
        WeeklyGoalRequest request, ClaimsPrincipal principal, WordOsDbContext db, CancellationToken ct)
    {
        if (!MiniValidator.TryValidate(request, out var errors)) return Results.ValidationProblem(errors);
        if (principal.UserId() is not { } userId
            || await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct) is not { } user) return Results.Unauthorized();

        user.ChooseWeeklyGoal(request.Days);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { goalDays = user.WeeklyGoalDays });
    }
}
