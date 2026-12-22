namespace WordOs.Domain.Progress;

/// <summary>A closed week. Only the first-view receipt can change after insertion.</summary>
public sealed class WeeklyReport
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid UserId { get; init; }
    public required DateOnly WeekStart { get; init; }
    public required DateOnly WeekEnd { get; init; }
    public string ReportStatus { get; init; } = "READY";
    public int TotalWordsAdded { get; init; }
    public int TotalWordsActivated { get; init; }
    public int LearningDays { get; init; }
    public int LearningSessions { get; init; }
    public long? LearningDuration { get; init; } // milliseconds
    public double? DailyMissionCompletionRate { get; init; }
    public double? WeeklyReviewAccuracy { get; init; }
    public bool? FilmCompletionStatus { get; init; }
    public bool GoalMet { get; init; }
    public required string ReportDataJson { get; init; }
    public required DateTimeOffset GeneratedAt { get; init; }
    public DateTimeOffset? ViewedAt { get; private set; }
    public string? ViewedSessionId { get; private set; }
}
