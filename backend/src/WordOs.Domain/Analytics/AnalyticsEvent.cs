using System.Security.Cryptography;
using System.Text;
using WordOs.Domain.Common;

namespace WordOs.Domain.Analytics;

/// <summary>Who wrote the event: the phone, or the server itself.</summary>
public enum AnalyticsSource
{
    Client,
    Server,
}

/// <summary>
/// One thing that happened, at the grain nothing else records (ADR-125).
/// </summary>
/// <remarks>
/// The schema already holds a great deal of history — sessions, their items,
/// word events, level changes, weekly reviews, feedback — and none of that is
/// copied here. Rule §32 of the admin brief is the same as this codebase's
/// habit: one fact is stored once, and every chart is a query over it.
///
/// What lives here is what had nowhere else to go:
///
/// * <b>attempt history</b> — a session item keeps its attempt count and its
///   last answer, so the second of three wrong answers, and how long each one
///   took, was gone the moment the third arrived;
/// * <b>why an AI judgement failed</b> — Writing's and Speaking's observations
///   were returned to the phone and never kept, so "Speaking failed" could not
///   be told apart from "never used the word";
/// * <b>what the learner did on the screen</b> — opening a translation,
///   replaying a clip, asking for a hint, leaving mid-exercise. Only the phone
///   sees these.
///
/// Append-only, like <see cref="Users.ActivityEvent"/>, and for the same
/// reason: a figure on the dashboard must be traceable to the rows behind it.
/// It carries no free text the learner typed — <see cref="PropsJson"/> is
/// bounded and holds flags, counts and identifiers.
/// </remarks>
public class AnalyticsEvent
{
    private AnalyticsEvent() { } // EF Core

    /// <summary>Longest props document accepted, in characters.</summary>
    public const int MaxPropsLength = 2048;

    public long Id { get; private set; }

    /// <summary>
    /// The event's own identity, unique across the table (ADR-143).
    /// </summary>
    /// <remarks>
    /// What makes delivery safe to repeat. The phone makes one when the thing
    /// happens, so the same batch sent twice is stored once; the server derives
    /// one from <i>what</i> happened (<see cref="AnalyticsEventId.From"/>), so
    /// one answer, one activation or one session start cannot be written twice
    /// whatever called the code that writes it.
    /// </remarks>
    public Guid EventId { get; private set; }

    public Guid UserId { get; private set; }

    /// <summary>A name from <see cref="AnalyticsEventNames"/>, snake_case.</summary>
    public string Name { get; private set; } = string.Empty;

    public AnalyticsSource Source { get; private set; }

    /// <summary>When it happened, by the clock of whoever saw it.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>When the server stored it — the phone may batch, or be offline.</summary>
    public DateTimeOffset ReceivedAt { get; private set; }

    /// <summary>
    /// The application session (<c>session_id</c> of the event schema).
    /// </summary>
    /// <remarks>
    /// Not a skill session: "app session" is what App Time is measured over,
    /// and one of them can hold three lessons or none. Builds before ADR-143
    /// made a new id on every foreground, so counting distinct ids over-counts;
    /// the admin area derives sessions from activity instead.
    /// </remarks>
    public string? AppSessionId { get; private set; }

    /// <summary>The learning session — skill session or weekly review — this was part of.</summary>
    public Guid? SessionId { get; private set; }

    public Guid? WordId { get; private set; }

    public SkillType? Skill { get; private set; }

    /// <summary>The attempt this was, 1-based, where attempts apply.</summary>
    public int? Attempt { get; private set; }

    /// <summary><c>pass</c>, <c>fail</c>, <c>ok</c>, <c>error</c> — short and closed.</summary>
    public string? Result { get; private set; }

    public int? DurationMs { get; private set; }

    /// <summary>The content level in use, wire form (<c>B1_PLUS</c>).</summary>
    public string? ContentLevel { get; private set; }

    public string? Screen { get; private set; }

    public string? AppVersion { get; private set; }

    public string? Platform { get; private set; }

    /// <summary>Flags and counts specific to this event. JSON object, bounded.</summary>
    public string? PropsJson { get; private set; }

    public static AnalyticsEvent Create(
        Guid userId,
        string name,
        AnalyticsSource source,
        DateTimeOffset occurredAt,
        DateTimeOffset receivedAt,
        string? appSessionId = null,
        Guid? sessionId = null,
        Guid? wordId = null,
        SkillType? skill = null,
        int? attempt = null,
        string? result = null,
        int? durationMs = null,
        string? contentLevel = null,
        string? screen = null,
        string? appVersion = null,
        string? platform = null,
        string? propsJson = null,
        Guid? eventId = null)
    {
        if (!AnalyticsEventNames.IsKnown(name))
            throw new ArgumentException($"Unknown analytics event '{name}'.", nameof(name));

        return new AnalyticsEvent
        {
            EventId = eventId is { } given && given != Guid.Empty ? given : Guid.CreateVersion7(),
            UserId = userId,
            Name = name,
            Source = source,
            OccurredAt = occurredAt,
            ReceivedAt = receivedAt,
            AppSessionId = Bounded(appSessionId, 64),
            SessionId = sessionId,
            WordId = wordId,
            Skill = skill,
            Attempt = attempt is > 0 ? attempt : null,
            Result = Bounded(result, 16),
            // A negative or absurd duration is a clock that jumped, not a
            // learner who spent a week on one question.
            DurationMs = durationMs is >= 0 and <= 6 * 60 * 60 * 1000 ? durationMs : null,
            ContentLevel = Bounded(contentLevel, 8),
            Screen = Bounded(screen, 48),
            AppVersion = Bounded(appVersion, 32),
            Platform = Bounded(platform, 16),
            PropsJson = propsJson is { Length: > 0 and <= MaxPropsLength } ? propsJson : null,
        };
    }

    /// <summary>
    /// Reads a row written under a name since replaced as its current name.
    /// </summary>
    /// <remarks>
    /// The migration renames history, but an API still running the old build
    /// between the migration and the deploy writes the old name once more.
    /// </remarks>
    public void UseCanonicalName() => Name = AnalyticsEventNames.Canonical(Name);

    private static string? Bounded(string? value, int max)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        return text.Length <= max ? text : text[..max];
    }
}

/// <summary>
/// Identities derived from what an event is about (ADR-143).
/// </summary>
/// <remarks>
/// The MD5 of a readable key, read as a UUID. Not security — it is a stable
/// name — and MD5 because PostgreSQL computes the same value with
/// <c>md5(key)::uuid</c>, which is how the migration gives history the ids the
/// running service would have given it.
/// </remarks>
public static class AnalyticsEventId
{
    public static Guid From(string name, params object[] subject) =>
        Guid.ParseExact(
            Convert.ToHexStringLower(MD5.HashData(
                Encoding.UTF8.GetBytes($"{name}:{string.Join(':', subject)}"))), "N");
}

/// <summary>
/// The closed list of event names (admin brief §31, standardised in ADR-143).
/// </summary>
/// <remarks>
/// Closed on purpose. An open string is how an events table fills with
/// <c>translationOpened</c>, <c>translation_open</c> and <c>tr_open</c>, each
/// a third of the truth. Every name, who writes it, when, and what it must
/// carry is in <c>docs/11-EVENT-DICTIONARY.md</c>.
/// </remarks>
public static class AnalyticsEventNames
{
    // ── Written by the phone: what only the phone can see ───────────────────
    /// <summary>The app entered the foreground from the background, or started.</summary>
    public const string AppOpen = "app_open";
    public const string AppBackground = "app_background";
    /// <summary>One application session began (ADR-143: timeout from the server).</summary>
    public const string SessionStart = "session_start";
    public const string SessionEnd = "session_end";
    public const string ScreenViewed = "screen_viewed";
    public const string ScreenLeft = "screen_left";
    public const string TranslationOpened = "translation_opened";
    public const string AudioPlayed = "audio_played";
    public const string AudioReplayed = "audio_replayed";
    public const string AudioPaused = "audio_paused";
    public const string AudioCompleted = "audio_completed";
    public const string HintUsed = "hint_used";
    public const string FeedbackViewed = "feedback_viewed";
    public const string ExerciseExited = "exercise_exited";
    /// <remarks>
    /// Builds from 1.5.0 on report the tap with the notification's id, and the
    /// server writes this event for them (ADR-147). An older build sends it
    /// itself, with nothing to say which reminder it was.
    /// </remarks>
    public const string NotificationOpened = "notification_opened";
    public const string ApiError = "api_error";
    public const string EmptyStateShown = "empty_state_shown";
    /// <summary>The Daily Mission screen was opened (ADR-145).</summary>
    public const string DailyMissionViewed = "daily_mission_viewed";

    // ── Written by the server: official learning transitions ────────────────
    //
    // Each is written in the same transaction as the change it reports, so it
    // exists exactly when the change does. No phone may send one.
    public const string WordAdded = "word_added";
    /// <summary>A skill exercise was opened and its content built.</summary>
    public const string PracticeStarted = "practice_started";
    /// <summary>The first answer of an exercise or review — learning, not looking.</summary>
    public const string LearningSessionStarted = "learning_session_started";
    public const string LearningSessionEnded = "learning_session_ended";
    /// <summary>An evaluator could not return a usable judgement.</summary>
    public const string SkillEvaluationFailed = "skill_evaluation_failed";
    /// <summary>Every answer handed in for judgement, at every skill.</summary>
    public const string SkillAttemptSubmitted = "skill_attempt_submitted";
    public const string SkillPassed = "skill_passed";
    public const string SkillFailed = "skill_failed";
    public const string SkillRetryStarted = "skill_retry_started";
    public const string ReviewCompleted = "review_completed";
    public const string WordActivated = "word_activated";

    // ── Written by the server: detail behind a judgement ────────────────────
    public const string WritingEvaluated = "writing_evaluated";
    public const string SpeakingTurn = "speaking_turn";
    public const string SpeakingWordEvaluated = "speaking_word_evaluated";
    public const string ReviewAnswered = "review_answered";
    public const string AiCall = "ai_call";

    /// <summary>
    /// An exercise the learner walked away from. Written before the row is
    /// removed — abandoning deletes the session, so without this the only
    /// trace of an abandoned exercise was its absence. Covers exercises nobody
    /// answered anything in, which <see cref="LearningSessionEnded"/> does not.
    /// </summary>
    public const string SessionAbandoned = "session_abandoned";

    /// <summary>
    /// The reminders the server handed a phone to schedule (ADR-132). Not
    /// "sent": the phone fires them itself, offline (ADR-076), and nothing
    /// tells the server one went off. What it can know is what it planned,
    /// and that is recorded — once per distinct plan per day.
    /// </summary>
    public const string RemindersPlanned = "reminders_planned";

    /// <summary>
    /// Notifications switched off, in the app or in the phone's settings
    /// (<c>where</c>), and the last one that had been received (ADR-147).
    /// </summary>
    public const string NotificationsTurnedOff = "notifications_turned_off";
    public const string NotificationsTurnedOn = "notifications_turned_on";

    // ── Written by the server: the Daily Mission (ADR-145, ADR-146) ─────────
    //
    // Apart from the learning events on purpose. None of these is an official
    // skill result, and no figure about the five skills reads them.
    public const string DailyMissionGenerated = "daily_mission_generated";
    public const string DailyMissionStarted = "daily_mission_started";
    public const string DailyMissionItemCompleted = "daily_mission_item_completed";
    public const string DailyMissionCompleted = "daily_mission_completed";
    /// <summary>Begun, and the day ended first. Written when the next day is opened.</summary>
    public const string DailyMissionAbandoned = "daily_mission_abandoned";

    public const string SupplementalReviewStarted = "supplemental_review_started";
    public const string SupplementalReviewItemAnswered = "supplemental_review_item_answered";
    public const string SupplementalReviewCompleted = "supplemental_review_completed";
    public const string SupplementalReviewAbandoned = "supplemental_review_abandoned";

    public const string ReinforcementWordsSelected = "vocabulary_reinforcement_words_selected";
    public const string ReinforcementOptionSelected = "vocabulary_reinforcement_option_selected";
    public const string ReinforcementWordPresented = "vocabulary_reinforcement_word_presented";
    public const string ReinforcementWordReviewed = "vocabulary_reinforcement_word_reviewed";
    public const string ReinforcementCompleted = "vocabulary_reinforcement_completed";

    public const string WeeklyFilmGenerated = "weekly_film_generated";
    public const string WeeklyFilmViewed = "weekly_film_viewed";
    public const string WeeklyFilmCompleted = "weekly_film_completed";
    public const string WeeklyFilmReviewStarted = "weekly_film_review_started";
    public const string WeeklyFilmReviewCompleted = "weekly_film_review_completed";

    // ── Written by the server: rewards (ADR-151) ────────────────────────────
    //
    // Consequences of learning, never learning itself: no skill, day, streak
    // or session figure reads them.
    public const string AchievementUnlocked = "achievement_unlocked";
    public const string ShieldUpgraded = "shield_upgraded";
    public const string AvatarEvolved = "avatar_evolved";

    /// <summary>What a phone is allowed to send. Server events are not on it.</summary>
    public static readonly IReadOnlySet<string> ClientNames = new HashSet<string>
    {
        AppOpen, AppBackground, SessionStart, SessionEnd, ScreenViewed, ScreenLeft,
        TranslationOpened, AudioPlayed, AudioReplayed, AudioPaused, AudioCompleted,
        HintUsed, FeedbackViewed, ExerciseExited, NotificationOpened,
        ApiError, EmptyStateShown, DailyMissionViewed,
    };

    public static readonly IReadOnlySet<string> ServerNames = new HashSet<string>
    {
        WordAdded, PracticeStarted, LearningSessionStarted, LearningSessionEnded,
        SkillAttemptSubmitted, SkillEvaluationFailed, SkillPassed, SkillFailed, SkillRetryStarted,
        ReviewCompleted, WordActivated,
        WritingEvaluated, SpeakingTurn, SpeakingWordEvaluated,
        ReviewAnswered, AiCall, SessionAbandoned, RemindersPlanned,
        NotificationsTurnedOff, NotificationsTurnedOn,
        DailyMissionGenerated, DailyMissionStarted, DailyMissionItemCompleted,
        DailyMissionCompleted, DailyMissionAbandoned,
        SupplementalReviewStarted, SupplementalReviewItemAnswered,
        SupplementalReviewCompleted, SupplementalReviewAbandoned,
        ReinforcementWordsSelected, ReinforcementOptionSelected, ReinforcementWordPresented,
        ReinforcementWordReviewed, ReinforcementCompleted,
        WeeklyFilmGenerated, WeeklyFilmViewed, WeeklyFilmCompleted,
        WeeklyFilmReviewStarted, WeeklyFilmReviewCompleted,
        AchievementUnlocked, ShieldUpgraded, AvatarEvolved,
    };

    /// <summary>
    /// Written without the learner doing anything: the server making a plan,
    /// closing yesterday's, or finishing a film in the background.
    /// </summary>
    private static readonly IReadOnlySet<string> ServerOnItsOwn = new HashSet<string>
    {
        AiCall, RemindersPlanned, DailyMissionGenerated, DailyMissionAbandoned,
        SupplementalReviewAbandoned, ReinforcementWordsSelected, WeeklyFilmGenerated,
        AchievementUnlocked, ShieldUpgraded, AvatarEvolved,
    };

    /// <summary>
    /// Names the app used before ADR-143. Installed builds keep sending them.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> Renamed = new Dictionary<string, string>
    {
        ["app_opened"] = AppOpen,
        ["app_backgrounded"] = AppBackground,
        ["answer_submitted"] = SkillAttemptSubmitted,
    };

    public static string Canonical(string name) => Renamed.GetValueOrDefault(name, name);

    /// <summary>
    /// Server events a learner's own action caused, as opposed to the server
    /// talking to itself — what counts as "still using the app" when a session
    /// is measured.
    /// </summary>
    public static bool IsLearnerAction(AnalyticsEvent e) =>
        e.Source == AnalyticsSource.Client
            ? e.Name != SessionEnd
            : !ServerOnItsOwn.Contains(e.Name);

    /// <summary>Events that mean nothing without the learning session they belong to.</summary>
    public static readonly IReadOnlySet<string> NeedLearningSession = new HashSet<string>
    {
        PracticeStarted, LearningSessionStarted, LearningSessionEnded, SkillAttemptSubmitted,
        SkillEvaluationFailed, SkillRetryStarted, ReviewCompleted, SessionAbandoned,
        WritingEvaluated, SpeakingTurn, SpeakingWordEvaluated, ReviewAnswered,
        SupplementalReviewStarted, SupplementalReviewItemAnswered, SupplementalReviewCompleted,
        SupplementalReviewAbandoned, WeeklyFilmReviewStarted, WeeklyFilmReviewCompleted,
    };

    public static readonly IReadOnlySet<string> NeedWord = new HashSet<string>
    {
        WordAdded, WordActivated, SkillPassed, SkillFailed, SkillRetryStarted,
        WritingEvaluated, SpeakingWordEvaluated, ReviewAnswered,
        SupplementalReviewItemAnswered, ReinforcementWordPresented, ReinforcementWordReviewed,
    };

    public static readonly IReadOnlySet<string> NeedSkill = new HashSet<string>
    {
        PracticeStarted, SkillAttemptSubmitted, SkillPassed, SkillFailed, SkillRetryStarted,
        SessionAbandoned, SkillEvaluationFailed, WritingEvaluated, SpeakingTurn, SpeakingWordEvaluated,
    };

    public static bool IsKnown(string name) =>
        ClientNames.Contains(name) || ServerNames.Contains(name);
}
