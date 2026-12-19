using WordOs.Domain.Common;

namespace WordOs.Domain.Missions;

public enum SupplementalReviewStatus
{
    InProgress,
    Completed,
    Abandoned,
}

/// <summary>
/// One multiple-choice round over words that are not officially due.
/// </summary>
/// <remarks>
/// The questions, their order, the marking and the requeue are the weekly
/// review's own (<see cref="Review.WeeklyReview"/>, named by
/// <see cref="ReviewId"/>) — there is no second review engine. This row and its
/// <see cref="SupplementalReviewItem"/>s are what the review deliberately does
/// not keep: which word was chosen and why, what state it was in, and every
/// answer given, apart from the official attempts (ADR-145).
/// </remarks>
public class SupplementalReviewSession
{
    private SupplementalReviewSession() { } // EF Core

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid UserId { get; private set; }

    public Guid DailyMissionId { get; private set; }

    /// <summary>The weekly-review run that asked the questions.</summary>
    public Guid ReviewId { get; private set; }

    public int TotalWords { get; private set; }

    /// <summary>Words right on the first attempt — the weekly score's own standard.</summary>
    public int CorrectAnswers { get; private set; }

    public int IncorrectAnswers { get; private set; }

    /// <summary>0–100, of first attempts.</summary>
    public double AccuracyPercentage { get; private set; }

    public SupplementalReviewStatus Status { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public static SupplementalReviewSession Start(
        Guid userId, Guid missionId, Guid reviewId, int totalWords, DateTimeOffset now) => new()
    {
        UserId = userId,
        DailyMissionId = missionId,
        ReviewId = reviewId,
        TotalWords = totalWords,
        StartedAt = now,
    };

    public void RecordFirstAnswer(bool correct)
    {
        if (correct) CorrectAnswers++;
        else IncorrectAnswers++;
        AccuracyPercentage = Math.Round(100.0 * CorrectAnswers / (CorrectAnswers + IncorrectAnswers), 1);
    }

    public bool Complete(DateTimeOffset now)
    {
        if (Status != SupplementalReviewStatus.InProgress) return false;
        Status = SupplementalReviewStatus.Completed;
        CompletedAt = now;
        return true;
    }

    public bool Abandon()
    {
        if (Status != SupplementalReviewStatus.InProgress) return false;
        Status = SupplementalReviewStatus.Abandoned;
        return true;
    }
}

/// <summary>One answer in a supplemental review. Never an official attempt.</summary>
public class SupplementalReviewItem
{
    private SupplementalReviewItem() { } // EF Core

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid ReviewSessionId { get; private set; }

    public Guid WordId { get; private set; }

    /// <summary>What the word was when it was asked about — and still is.</summary>
    public WordState OriginalWordState { get; private set; }

    public double? PriorityScore { get; private set; }

    public string SelectedAnswer { get; private set; } = string.Empty;

    public bool IsCorrect { get; private set; }

    public int AttemptNumber { get; private set; }

    public DateTimeOffset AnsweredAt { get; private set; }

    public static SupplementalReviewItem Record(
        Guid sessionId, Guid wordId, WordState state, double? priority, string answer,
        bool correct, int attempt, DateTimeOffset now) => new()
    {
        ReviewSessionId = sessionId,
        WordId = wordId,
        OriginalWordState = state,
        PriorityScore = priority,
        SelectedAnswer = answer.Length <= 512 ? answer : answer[..512],
        IsCorrect = correct,
        AttemptNumber = attempt,
        AnsweredAt = now,
    };
}

/// <summary>Which experience put a word in front of the learner.</summary>
public enum ReinforcementSource
{
    SupplementalReview,
    Reading,
    Listening,
    WeeklyFilm,
}

public enum ReinforcementStatus
{
    /// <summary>Shown to the learner: asked about, in the passage, or said in the film.</summary>
    Presented,

    /// <summary>Answered about.</summary>
    Reviewed,

    /// <summary>The whole activity it was part of was finished.</summary>
    Completed,
}

/// <summary>
/// One use of one word in one reinforcement experience.
/// </summary>
/// <remarks>
/// What stops the same ten words coming back every day. A row is written when a
/// word is actually <i>shown</i> — the question is answered, the passage that
/// contains it is handed over, the film that says it is opened — and never when
/// it is merely selected, so a mission nobody opened uses nothing up.
/// Selection reads the latest <see cref="CooldownUntil"/> for each word.
/// </remarks>
public class WordReinforcement
{
    private WordReinforcement() { } // EF Core

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid UserId { get; private set; }

    public Guid WordId { get; private set; }

    public Guid DailyMissionId { get; private set; }

    /// <summary>Null for the film, which is watched and not chosen.</summary>
    public ReinforcementMode? ReinforcementMode { get; private set; }

    public ReinforcementSource SourceType { get; private set; }

    public ReinforcementStatus Status { get; private set; }

    public DateTimeOffset SelectedAt { get; private set; }

    public DateTimeOffset PresentedAt { get; private set; }

    public DateTimeOffset? ReviewedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>How many times this word had been reinforced, this one included.</summary>
    public int ReviewCount { get; private set; }

    public DateTimeOffset LastReviewedAt { get; private set; }

    /// <summary>When it may be chosen again.</summary>
    public DateTimeOffset CooldownUntil { get; private set; }

    /// <summary>Whether the first answer about it was right, where one was given.</summary>
    public bool? FirstAnswerCorrect { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static WordReinforcement Present(
        Guid userId, Guid wordId, Guid missionId, ReinforcementSource source, ReinforcementMode? mode,
        DateTimeOffset selectedAt, int previousReviews, int cooldownDays, DateTimeOffset now) => new()
    {
        UserId = userId,
        WordId = wordId,
        DailyMissionId = missionId,
        SourceType = source,
        ReinforcementMode = mode,
        SelectedAt = selectedAt,
        PresentedAt = now,
        LastReviewedAt = now,
        ReviewCount = previousReviews + 1,
        CooldownUntil = now.AddDays(cooldownDays),
        CreatedAt = now,
        UpdatedAt = now,
    };

    public void Review(bool? correct, int cooldownDays, DateTimeOffset now)
    {
        ReviewedAt ??= now;
        FirstAnswerCorrect ??= correct;
        if (Status == ReinforcementStatus.Presented) Status = ReinforcementStatus.Reviewed;
        LastReviewedAt = now;
        CooldownUntil = now.AddDays(cooldownDays);
        UpdatedAt = now;
    }

    public void Complete(DateTimeOffset now)
    {
        if (Status == ReinforcementStatus.Completed) return;
        Status = ReinforcementStatus.Completed;
        CompletedAt = now;
        UpdatedAt = now;
    }
}
