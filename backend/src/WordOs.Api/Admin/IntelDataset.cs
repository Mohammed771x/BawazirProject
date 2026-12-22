using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WordOs.Api.Notifications;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Levels;
using WordOs.Domain.Missions;
using WordOs.Domain.Notifications;
using WordOs.Domain.Review;
using WordOs.Domain.Sessions;
using WordOs.Domain.Users;
using WordOs.Domain.Words;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Admin;

/// <summary>
/// Every threshold the admin area judges by (rule R3).
/// </summary>
/// <remarks>
/// "Overdue", "abandoned", "inactive", "weak" — each is a number someone will
/// want to argue with, so none of them is a constant. Section <c>AdminIntel</c>.
/// </remarks>
public sealed class AdminIntelOptions
{
    public const string SectionName = "AdminIntel";

    /// <summary>
    /// A silence this long ends an application session (ADR-143).
    /// </summary>
    /// <remarks>
    /// The only session timeout there is. The phone is told it, the admin area
    /// cuts history by it, and a learning session's duration leaves out gaps as
    /// long as it — so no two figures can disagree about what one visit was.
    /// </remarks>
    public int SessionTimeoutMinutes { get; init; } = 30;

    /// <summary>A due skill untouched this long is overdue.</summary>
    public int OverdueDays { get; init; } = 3;

    /// <summary>An unfinished session older than this was abandoned, whether or not anyone said so.</summary>
    public int AbandonAfterHours { get; init; } = 24;

    /// <summary>No activity for this long reads as inactive.</summary>
    public int InactiveDays { get; init; } = 3;

    /// <summary>
    /// A session longer than this is a resumed one, not a long one, and is left
    /// out of durations — the median was 16 seconds and the mean 45 minutes
    /// before this existed (see the Overview's own remark).
    /// </summary>
    public int SessionCapMinutes { get; init; } = 60;

    /// <summary>First-attempt accuracy below this is "weak" at a skill.</summary>
    public double WeakAccuracy { get; init; } = 0.6;

    /// <summary>Fewest decisions before an accuracy is believed.</summary>
    public int MinimumSample { get; init; } = 3;

    /// <summary>An answer that took longer than this is a long idle.</summary>
    public int LongIdleSeconds { get; init; } = 120;

    /// <summary>Leaving a lesson screen sooner than this is an immediate back.</summary>
    public int ImmediateBackSeconds { get; init; } = 4;

    /// <summary>Replays of one clip that count as struggling to hear it.</summary>
    public int ReplayStruggle { get; init; } = 3;

    /// <summary>Most users any list in the admin area returns at once.</summary>
    public int MaxListedUsers { get; init; } = 200;

    /// <summary>
    /// A lesson started this soon after a reminder was opened counts as the
    /// reminder's conversion — a time link, never proof of cause (ADR-132).
    /// </summary>
    public int NotificationConversionMinutes { get; init; } = 30;

    /// <summary>
    /// Days measured on each side of a decision or change when nobody said
    /// otherwise — two weeks covers one full pass of the five-skill pipeline.
    /// </summary>
    public int EvaluationWindowDays { get; init; } = 14;

    /// <summary>A relative change smaller than this reads as "no change".</summary>
    public double FlatChange { get; init; } = 0.05;

    /// <summary>Most rounds of tool calls WordOS AI may take for one message before it must answer.</summary>
    public int AgentMaxRounds { get; init; } = 4;

    /// <summary>A tool result this recent, with the same arguments in the same conversation, is reused.</summary>
    public int AgentCacheMinutes { get; init; } = 10;

    /// <summary>Earlier messages of the conversation the model sees with each new one.</summary>
    public int AgentHistoryMessages { get; init; } = 12;

    /// <summary>
    /// How long one step may take. The model runs on Groq's free tier, whose
    /// per-minute limit the AI service waits out for up to 45 seconds before a
    /// call of its own, so a step needs more than the lesson timeout (ADR-134).
    /// </summary>
    public int AgentStepTimeoutSeconds { get; init; } = 100;
}

/// <summary>
/// Everything the admin area reads, loaded once per request (ADR-125).
/// </summary>
/// <remarks>
/// <b>In memory, on purpose, for now.</b> The product owner's instruction was
/// that the user base is small and the design should not be bent around a
/// scale it does not have. At forty learners the whole history is a few
/// thousand rows, and computing in C# keeps every metric's definition in one
/// readable place instead of spread over SQL.
///
/// The ceiling is known and the exit is cheap: when this load grows slow,
/// each metric becomes a query over the same tables — nothing about the
/// definitions or the API shape changes. Measure before moving.
/// </remarks>
public sealed class IntelDataset
{
    public required DateTimeOffset Now { get; init; }
    public required WordOsConfiguration Config { get; init; }
    public required AdminIntelOptions Options { get; init; }
    public required IReadOnlyList<User> Learners { get; init; }
    public required IReadOnlyList<Word> Words { get; init; }
    public required IReadOnlyList<SkillSession> Sessions { get; init; }
    public required IReadOnlyList<WeeklyReview> Reviews { get; init; }
    public required IReadOnlyList<LevelChangeRecord> LevelChanges { get; init; }
    public required IReadOnlyList<ActivityEvent> Activity { get; init; }
    public required IReadOnlyList<AnalyticsEvent> Events { get; init; }
    public required IReadOnlyList<FeedbackMessage> Feedback { get; init; }

    /// <summary>Daily missions, their words, and what was reinforced (ADR-145).</summary>
    public IReadOnlyList<DailyMission> Missions { get; init; } = [];
    public IReadOnlyList<SupplementalReviewSession> Rounds { get; init; } = [];
    public IReadOnlyList<SupplementalReviewItem> RoundAnswers { get; init; } = [];
    public IReadOnlyList<WordReinforcement> Reinforcements { get; init; } = [];
    public IReadOnlyList<FilmRow> Films { get; init; } = [];

    /// <summary>Every notification that was not taken back, and what it led to (ADR-147).</summary>
    public IReadOnlyList<NotificationLog> Notifications { get; init; } = [];
    public IReadOnlyList<NotificationEvent> NotificationPractice { get; init; } = [];
    public IReadOnlyList<NotificationPreferences> NotificationPreferences { get; init; } = [];

    /// <summary>The Owner's attribution window, in hours.</summary>
    public int AttributionHours { get; init; } = new NotificationSettings().AttributionHours;

    /// <summary>A weekly film without its screenplay or its voices.</summary>
    public sealed record FilmRow(
        Guid Id, Guid UserId, FilmStatus Status, DateTimeOffset CreatedAt, DateTimeOffset? OpenedAt,
        DateTimeOffset? WatchedAt, int Words, int Used, int Tokens, string Model);

    public static async Task<IntelDataset> LoadAsync(
        WordOsDbContext db,
        WordOsConfiguration config,
        AdminIntelOptions options,
        DateTimeOffset now,
        CancellationToken ct)
    {
        // Learners only (ADR-052): Owner and Analyst accounts exist to test and
        // to read, and every per-learner figure would otherwise count them.
        var learners = await db.Users.AsNoTracking()
            .Where(u => u.Role == UserRole.User)
            .Include(u => u.Interests)
            .Include(u => u.SkillLevels)
            .AsSplitQuery()
            .ToListAsync(ct);

        var ids = learners.Select(u => u.Id).ToHashSet();

        // Deleted words included: the journey a learner gave up on is evidence
        // too, and where they gave up is part of it (ADR-071).
        var words = await db.Words.AsNoTracking().IgnoreQueryFilters()
            .Where(w => ids.Contains(w.UserId))
            .Include(w => w.Skills)
            .Include(w => w.Events)
            .AsSplitQuery()
            .ToListAsync(ct);

        var sessions = await db.SkillSessions.AsNoTracking()
            .Where(s => ids.Contains(s.UserId))
            .Include(s => s.Items)
            .AsSplitQuery()
            .ToListAsync(ct);

        var reviews = await db.WeeklyReviews.AsNoTracking()
            .Where(r => ids.Contains(r.UserId))
            .Include(r => r.Items)
            .AsSplitQuery()
            .ToListAsync(ct);

        var levelChanges = await db.LevelChanges.AsNoTracking()
            .Where(l => ids.Contains(l.UserId)).ToListAsync(ct);

        var activity = await db.ActivityEvents.AsNoTracking()
            .Where(a => ids.Contains(a.UserId)).ToListAsync(ct);

        var events = await db.AnalyticsEvents.AsNoTracking()
            .Where(e => ids.Contains(e.UserId)).ToListAsync(ct);
        foreach (var e in events) e.UseCanonicalName();

        var feedback = await db.FeedbackMessages.AsNoTracking()
            .Where(f => ids.Contains(f.UserId)).ToListAsync(ct);

        var missions = await db.DailyMissions.AsNoTracking()
            .Where(m => ids.Contains(m.UserId)).Include(m => m.Items).AsSplitQuery().ToListAsync(ct);
        var rounds = await db.SupplementalReviewSessions.AsNoTracking()
            .Where(r => ids.Contains(r.UserId)).ToListAsync(ct);
        var roundIds = rounds.Select(r => r.Id).ToHashSet();
        var answers = await db.SupplementalReviewItems.AsNoTracking()
            .Where(i => roundIds.Contains(i.ReviewSessionId)).ToListAsync(ct);
        var reinforcements = await db.WordReinforcements.AsNoTracking()
            .Where(h => ids.Contains(h.UserId)).ToListAsync(ct);
        // Never the voices: they are the one large thing in the database.
        var films = (await db.WeeklyFilms.AsNoTracking().Where(f => ids.Contains(f.UserId))
                .Select(f => new
                {
                    f.Id, f.UserId, f.Status, f.CreatedAt, f.OpenedAt, f.WatchedAt, f.WordIds, f.UsedWordIds, f.AiTokens, f.AiModel,
                }).ToListAsync(ct))
            .Select(f => new FilmRow(f.Id, f.UserId, f.Status, f.CreatedAt, f.OpenedAt, f.WatchedAt,
                f.WordIds.Count, f.UsedWordIds.Count, f.AiTokens, f.AiModel)).ToList();

        var notifications = await db.NotificationLogs.AsNoTracking()
            .Where(n => ids.Contains(n.UserId) && n.Status != NotificationStatus.Cancelled && n.ScheduledAt <= now)
            .ToListAsync(ct);
        var practice = await db.NotificationEvents.AsNoTracking()
            .Where(e => ids.Contains(e.UserId) && (e.EventType == NotificationEventType.PracticeStarted
                                                   || e.EventType == NotificationEventType.PracticeCompleted))
            .ToListAsync(ct);
        var preferences = await db.NotificationPreferences.AsNoTracking()
            .Where(x => ids.Contains(x.UserId)).ToListAsync(ct);

        return new IntelDataset
        {
            Notifications = notifications,
            NotificationPractice = practice,
            NotificationPreferences = preferences,
            AttributionHours = await AttributionHoursAsync(db, ct),
            Missions = missions,
            Rounds = rounds,
            RoundAnswers = answers,
            Reinforcements = reinforcements,
            Films = films,
            Now = now,
            Config = config,
            Options = options,
            Learners = learners,
            Words = words,
            Sessions = sessions,
            Reviews = reviews,
            LevelChanges = levelChanges,
            Activity = activity,
            Events = events,
            Feedback = feedback,
        };
    }

    /// <summary>What the Owner saved, or the shipped value.</summary>
    private static async Task<int> AttributionHoursAsync(WordOsDbContext db, CancellationToken ct)
    {
        var shipped = new NotificationSettings().AttributionHours;
        var saved = await db.ProductSettings.AsNoTracking()
            .Where(s => s.Key == NotificationSettingsStore.Key).Select(s => s.ValueJson).FirstOrDefaultAsync(ct);
        if (saved is null) return shipped;
        using var document = JsonDocument.Parse(saved);
        return document.RootElement.TryGetProperty("attributionHours", out var v) && v.TryGetInt32(out var hours) ? hours : shipped;
    }

    // ── Days ─────────────────────────────────────────────────────────────────

    /// <summary>The reporting day an instant falls on (ADR-052's fixed offset).</summary>
    public DateOnly Day(DateTimeOffset t) =>
        DateOnly.FromDateTime(t.ToOffset(TimeSpan.FromHours(Config.ReportingUtcOffsetHours)).DateTime);

    public DateTimeOffset StartOf(DateOnly day) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue),
            TimeSpan.FromHours(Config.ReportingUtcOffsetHours)).ToUniversalTime();

    /// <summary>
    /// The first day of a day's week: Saturday, the start of the working week
    /// the audience keeps (ADR-052's same reasoning as the fixed offset).
    /// </summary>
    public static DateOnly WeekOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 1) % 7));

    // ── Per-learner indexes, built on first use ──────────────────────────────

    private Dictionary<Guid, List<Word>>? _wordsByUser;
    public IReadOnlyList<Word> WordsOf(Guid userId) =>
        (_wordsByUser ??= Words.GroupBy(w => w.UserId).ToDictionary(g => g.Key, g => g.ToList()))
        .GetValueOrDefault(userId) ?? [];

    private Dictionary<Guid, List<SkillSession>>? _sessionsByUser;
    public IReadOnlyList<SkillSession> SessionsOf(Guid userId) =>
        (_sessionsByUser ??= Sessions.GroupBy(s => s.UserId).ToDictionary(g => g.Key, g => g.ToList()))
        .GetValueOrDefault(userId) ?? [];

    private Dictionary<Guid, DailyMission>? _missionById;
    public DailyMission? MissionById(Guid id) =>
        (_missionById ??= Missions.ToDictionary(m => m.Id)).GetValueOrDefault(id);

    private ILookup<Guid, NotificationEvent>? _practiceByNotification;
    public IEnumerable<NotificationEvent> PracticeAfter(Guid notificationId) =>
        (_practiceByNotification ??= NotificationPractice.ToLookup(e => e.NotificationId))[notificationId];

    private ILookup<Guid, WordReinforcement>? _reinforcementsByUser;
    public IEnumerable<WordReinforcement> ReinforcementsOf(Guid userId) =>
        (_reinforcementsByUser ??= Reinforcements.ToLookup(h => h.UserId))[userId];

    private Dictionary<Guid, List<WeeklyReview>>? _reviewsByUser;
    public IReadOnlyList<WeeklyReview> ReviewsOf(Guid userId) =>
        (_reviewsByUser ??= Reviews.GroupBy(s => s.UserId).ToDictionary(g => g.Key, g => g.ToList()))
        .GetValueOrDefault(userId) ?? [];

    private Dictionary<Guid, List<AnalyticsEvent>>? _eventsByUser;
    public IReadOnlyList<AnalyticsEvent> EventsOf(Guid userId) =>
        (_eventsByUser ??= Events.GroupBy(s => s.UserId).ToDictionary(g => g.Key, g => g.ToList()))
        .GetValueOrDefault(userId) ?? [];

    private readonly Dictionary<Guid, AppUsage> _usage = [];

    /// <summary>This learner's app opens, sessions and time on screen.</summary>
    public AppUsage UsageOf(Guid userId) =>
        _usage.TryGetValue(userId, out var u) ? u
            : _usage[userId] = AppUsage.Of(EventsOf(userId), TimeSpan.FromMinutes(Options.SessionTimeoutMinutes));

    private readonly Dictionary<Guid, DateTimeOffset?[]> _journeys = [];

    /// <summary>When this learner first reached each stage of <see cref="Funnel.Stages"/>.</summary>
    public DateTimeOffset?[] JourneyOf(User u) =>
        _journeys.TryGetValue(u.Id, out var j) ? j : _journeys[u.Id] = Funnel.Journey(this, u);

    private readonly Dictionary<Guid, LearnerOrigin> _origins = [];

    /// <summary>The platform and version a learner was first seen on.</summary>
    /// <remarks>
    /// First, because it cannot change afterwards. Filed under their latest
    /// version, learners who stay long enough to update would gather in the
    /// newest one and make every release look like an improvement.
    /// </remarks>
    public LearnerOrigin OriginOf(Guid userId)
    {
        if (_origins.TryGetValue(userId, out var known)) return known;
        var events = EventsOf(userId).OrderBy(e => e.OccurredAt).ThenBy(e => e.Id).ToList();
        return _origins[userId] = new(
            events.FirstOrDefault(e => e.Platform is not null)?.Platform!.ToLowerInvariant() ?? LearnerOrigin.Unknown,
            events.FirstOrDefault(e => e.AppVersion is not null)?.AppVersion ?? LearnerOrigin.Unknown);
    }

    private IReadOnlyList<LearningSession>? _learning;

    /// <summary>Every learning session there has been, free practice included.</summary>
    public IReadOnlyList<LearningSession> LearningSessions => _learning ??= Events
        .Where(e => e.Name == AnalyticsEventNames.LearningSessionStarted && e.SessionId is not null)
        .Select(e => new LearningSession(e.SessionId!.Value, e.UserId, e.Skill,
            IntelMetrics.Prop<string>(e, "kind") ?? "skill",
            IntelMetrics.Prop<bool?>(e, "practice") == true, e.OccurredAt))
        .ToList();

    private Dictionary<Guid, List<LearningSession>>? _learningByUser;
    public IReadOnlyList<LearningSession> LearningOf(Guid userId) =>
        (_learningByUser ??= LearningSessions.Where(l => !l.IsPractice).GroupBy(l => l.UserId)
            .ToDictionary(g => g.Key, g => g.ToList()))
        .GetValueOrDefault(userId) ?? [];

    private HashSet<Guid>? _learningIds;

    /// <summary>Whether anything was answered in this exercise.</summary>
    public bool IsLearning(SkillSession s) =>
        (_learningIds ??= LearningSessions.Select(l => l.Id).ToHashSet()).Contains(s.Id);

    private ILookup<Guid, AnalyticsEvent>? _screenLeft;
    private Dictionary<Guid, AnalyticsEvent>? _ended;
    private Dictionary<Guid, SkillSession>? _sessionById;
    private Dictionary<Guid, WeeklyReview>? _reviewById;

    /// <summary>
    /// How long an exercise or review was actually worked on.
    /// </summary>
    /// <remarks>
    /// The phone's screen time when it reported any — the lesson in front of
    /// the learner, across every visit to it. Builds before ADR-143 let that
    /// clock run while the app was in the background, so the time it was away
    /// is taken out. Otherwise the active time the server measured when the
    /// session ended; otherwise the wall-clock duration of one finished within
    /// the cap. Otherwise unknown, and left out rather than guessed.
    /// </remarks>
    public double? LearningMs(Guid sessionId)
    {
        _screenLeft ??= Events.Where(e => e.Name == AnalyticsEventNames.ScreenLeft && e.SessionId is not null)
            .ToLookup(e => e.SessionId!.Value);
        var screen = _screenLeft[sessionId].Sum(ScreenMs);
        if (screen > 0) return screen;

        _ended ??= Events.Where(e => e.Name == AnalyticsEventNames.LearningSessionEnded && e.SessionId is not null)
            .DistinctBy(e => e.SessionId).ToDictionary(e => e.SessionId!.Value);
        if (_ended.GetValueOrDefault(sessionId)?.DurationMs is > 0 and var measured) return measured;

        _sessionById ??= Sessions.ToDictionary(s => s.Id);
        if (_sessionById.GetValueOrDefault(sessionId) is { } session) return DurationMs(session);

        _reviewById ??= Reviews.ToDictionary(r => r.Id);
        return _reviewById.GetValueOrDefault(sessionId) is { CompletedAt: { } done } review
               && done - review.StartedAt <= TimeSpan.FromMinutes(Options.SessionCapMinutes)
            ? (done - review.StartedAt).TotalMilliseconds
            : null;
    }

    /// <summary>One <c>screen_left</c>'s time with the app really in front.</summary>
    public double ScreenMs(AnalyticsEvent e) =>
        e.DurationMs is not { } ms ? 0
        : IntelMetrics.Prop<bool?>(e, "foregroundOnly") == true ? ms
        : UsageOf(e.UserId).PresentMs(e.OccurredAt.AddMilliseconds(-ms), e.OccurredAt);

    private Dictionary<Guid, Word>? _wordById;
    public Word? WordById(Guid? id) => id is null ? null
        : (_wordById ??= Words.ToDictionary(w => w.Id)).GetValueOrDefault(id.Value);

    private Dictionary<Guid, User>? _learnerById;
    public User? LearnerById(Guid id) =>
        (_learnerById ??= Learners.ToDictionary(u => u.Id)).GetValueOrDefault(id);

    private Dictionary<Guid, List<DateTimeOffset>>? _activityTimes;

    /// <summary>
    /// Every moment this learner was demonstrably doing something.
    /// </summary>
    /// <remarks>
    /// The union of everything durable — sign-ins, sessions, words added,
    /// reviews, feedback, and the phone's own events. A moved clock
    /// (<see cref="ActivityType.ScheduleAdvanced"/>) is the Owner's doing, not
    /// the learner's, and is left out.
    /// </remarks>
    public IReadOnlyList<DateTimeOffset> ActivityOf(Guid userId)
    {
        _activityTimes ??= BuildActivity();
        return _activityTimes.GetValueOrDefault(userId) ?? [];
    }

    private Dictionary<Guid, List<DateTimeOffset>> BuildActivity()
    {
        var map = new Dictionary<Guid, List<DateTimeOffset>>();
        void Add(Guid u, DateTimeOffset t)
        {
            if (!map.TryGetValue(u, out var list)) map[u] = list = [];
            list.Add(t);
        }

        foreach (var a in Activity.Where(a => a.Type != ActivityType.ScheduleAdvanced)) Add(a.UserId, a.CreatedAt);
        foreach (var s in Sessions)
        {
            Add(s.UserId, s.StartedAt);
            if (s.CompletedAt is { } c) Add(s.UserId, c);
        }
        foreach (var w in Words) Add(w.UserId, w.AddedAt);
        foreach (var r in Reviews) Add(r.UserId, r.StartedAt);
        foreach (var f in Feedback) Add(f.UserId, f.CreatedAt);
        foreach (var e in Events.Where(e => e.Source == AnalyticsSource.Client)) Add(e.UserId, e.OccurredAt);

        foreach (var list in map.Values) list.Sort();
        return map;
    }

    private Dictionary<Guid, HashSet<DateOnly>>? _activeDays;

    public IReadOnlySet<DateOnly> ActiveDaysOf(Guid userId)
    {
        _activeDays ??= Learners.ToDictionary(
            u => u.Id, u => ActivityOf(u.Id).Select(Day).ToHashSet());
        return _activeDays.GetValueOrDefault(userId) ?? [];
    }

    public DateTimeOffset? LastActiveAt(Guid userId) =>
        ActivityOf(userId) is { Count: > 0 } list ? list[^1] : null;

    // ── Session facts every page needs ───────────────────────────────────────

    /// <summary>
    /// An unfinished session nobody will come back to.
    /// </summary>
    /// <remarks>
    /// Explicitly abandoned sessions are deleted and survive only as
    /// <see cref="AnalyticsEventNames.SessionAbandoned"/>; this is the other
    /// kind — left open, past the point anyone resumes.
    /// </remarks>
    public bool IsStale(SkillSession s) =>
        !s.IsComplete && Now - s.StartedAt > TimeSpan.FromHours(Options.AbandonAfterHours);

    /// <summary>How long a finished session took, or null when that is not knowable.</summary>
    public double? DurationMs(SkillSession s) =>
        s.CompletedAt is { } c && c - s.StartedAt <= TimeSpan.FromMinutes(Options.SessionCapMinutes)
            ? (c - s.StartedAt).TotalMilliseconds
            : null;

    /// <summary>The learner's level, for filtering: Reading's, measured if measured.</summary>
    public static CefrLevel? LevelOf(User u)
    {
        var reading = u.SkillLevels.FirstOrDefault(l => l.Skill == SkillType.Reading);
        return reading?.SystemAssessedLevel ?? reading?.UserSelectedLevel;
    }
}

/// <summary>A period, and the one before it of the same length.</summary>
public sealed record IntelPeriod(DateTimeOffset From, DateTimeOffset To)
{
    public TimeSpan Length => To - From;
    public DateTimeOffset PrevFrom => From - Length;
    public DateTimeOffset PrevTo => From;

    public bool Contains(DateTimeOffset t) => t >= From && t < To;
    public bool PrevContains(DateTimeOffset t) => t >= PrevFrom && t < PrevTo;
}
