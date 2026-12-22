using WordOs.Domain.Common;

namespace WordOs.Domain.Notifications;

/// <summary>What a notification is about — the grain the reports compare.</summary>
public enum NotificationType
{
    SkillReady,
    DailyMission,
    VocabularyReview,
    WeeklyFilm,
    Progress,
}

/// <summary>
/// The exact circumstance a notification speaks to (ADR-147).
/// </summary>
/// <remarks>
/// Finer than <see cref="NotificationType"/> because one type can be true for
/// two reasons that need two sentences: a mission nobody has opened and one
/// left half-way are both "Daily Mission", and "your mission is waiting" is the
/// wrong thing to say to somebody who has done four of its five parts.
/// </remarks>
public enum NotificationSituation
{
    /// <summary>Words have newly become due at a skill.</summary>
    SkillReady,

    /// <summary>The day has a mission in it and it has not been begun.</summary>
    MissionWaiting,

    /// <summary>Today's mission was begun and is not finished.</summary>
    MissionUnfinished,

    /// <summary>Words are ripe for the weekly challenge (ADR-089).</summary>
    ReviewChallenge,

    /// <summary>Nothing is due, and some words keep being missed (ADR-145).</summary>
    ReviewDifficult,

    /// <summary>The week's film can be watched (ADR-146).</summary>
    WeeklyFilm,

    /// <summary>Words due at the last skill: one lesson from Active.</summary>
    AlmostActive,

    /// <summary>The learner has never added a word.</summary>
    FirstWord,
}

public enum NotificationStatus
{
    /// <summary>On the phone, and its time has not come.</summary>
    Scheduled,

    /// <summary>
    /// Its time came while the phone was holding it. Known without the phone
    /// saying anything, so a learner who never comes back is still counted.
    /// </summary>
    Sent,

    /// <summary>The phone said its system took it off the list and showed it.</summary>
    Delivered,

    Opened,

    /// <summary>The phone said it never went off, or was not allowed to.</summary>
    Failed,

    /// <summary>Taken back before its time: the reason for it went away.</summary>
    Cancelled,
}

public enum NotificationEventType
{
    Scheduled,
    Sent,
    Delivered,
    Opened,
    Failed,
    Cancelled,

    /// <summary>A lesson, review or film begun after this was opened.</summary>
    PracticeStarted,

    /// <summary>One of those, finished.</summary>
    PracticeCompleted,
}

/// <summary>When in the day a learner wants to hear from the app.</summary>
public enum PreferredTime
{
    Morning,
    Afternoon,
    Evening,
}

/// <summary>What a learner can do after a notification.</summary>
public enum NotificationActivity
{
    Skill,
    WeeklyReview,
    ReviewPractice,
    Reinforcement,
    Film,
    FilmReview,
}

/// <param name="Type">The type its figures are filed under.</param>
/// <param name="DeepLink">Where a tap goes. Never the home screen.</param>
/// <param name="Variables">What a template for it may mention.</param>
public sealed record SituationInfo(NotificationType Type, string DeepLink, IReadOnlyList<string> Variables);

public static class NotificationSituations
{
    /// <summary>
    /// The one table that ties a situation to its type, its destination and
    /// what may be said about it.
    /// </summary>
    public static readonly IReadOnlyDictionary<NotificationSituation, SituationInfo> All =
        new Dictionary<NotificationSituation, SituationInfo>
        {
            [NotificationSituation.SkillReady] = new(NotificationType.SkillReady, "/session/{skill}",
                [NotificationText.Skill, NotificationText.Words, NotificationText.Count]),
            [NotificationSituation.MissionWaiting] = new(NotificationType.DailyMission, "/mission", []),
            [NotificationSituation.MissionUnfinished] = new(NotificationType.DailyMission, "/mission",
                [NotificationText.Activities, NotificationText.Count]),
            // No number, by the instruction ADR-089 records: how many ripened
            // is bookkeeping, and a count makes a quiet week look like a failure.
            [NotificationSituation.ReviewChallenge] = new(NotificationType.VocabularyReview, "/weekly-review", []),
            [NotificationSituation.ReviewDifficult] = new(NotificationType.VocabularyReview, "/mission",
                [NotificationText.WordList, NotificationText.Words, NotificationText.Count]),
            [NotificationSituation.WeeklyFilm] = new(NotificationType.WeeklyFilm, "/weekly-film", []),
            [NotificationSituation.AlmostActive] = new(NotificationType.Progress, "/session/{skill}",
                [NotificationText.Skill, NotificationText.Words, NotificationText.Count]),
            [NotificationSituation.FirstWord] = new(NotificationType.Progress, "/add-word", []),
        };

    public static SituationInfo Info(this NotificationSituation situation) => All[situation];

    /// <summary>
    /// Whether this activity is the one the notification asked for.
    /// </summary>
    /// <remarks>
    /// Kept apart from "did they practise at all". A learner who opens a
    /// Listening notification and does Reading has learned, and the
    /// notification still did not do what it was sent for.
    /// </remarks>
    public static bool Asks(
        this NotificationSituation situation, SkillType? wanted, NotificationActivity did, SkillType? skill) =>
        situation switch
        {
            NotificationSituation.SkillReady or NotificationSituation.AlmostActive =>
                did == NotificationActivity.Skill && skill == wanted,
            NotificationSituation.ReviewChallenge =>
                did is NotificationActivity.WeeklyReview or NotificationActivity.ReviewPractice,
            NotificationSituation.ReviewDifficult => did == NotificationActivity.Reinforcement,
            NotificationSituation.WeeklyFilm => did is NotificationActivity.Film or NotificationActivity.FilmReview,
            // The day's mission is made of any of these, and a first word is
            // followed by whatever lesson it opens.
            _ => true,
        };
}
