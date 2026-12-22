using WordOs.Domain.Analytics;
using WordOs.Domain.Common;

namespace WordOs.Domain.Notifications;

/// <summary>What one learner wants to hear about, and when (ADR-147).</summary>
/// <remarks>
/// The account's, not the phone's: ADR-076 kept a single switch on the device,
/// which could not be measured and was forgotten with the installation. What
/// stays the phone's is its own system permission, reported in
/// <see cref="SystemPermission"/>.
/// </remarks>
public class NotificationPreferences
{
    private NotificationPreferences() { } // EF Core

    public Guid UserId { get; private set; }

    public bool NotificationsEnabled { get; private set; } = true;

    public PreferredTime PreferredTime { get; private set; }

    /// <summary>An IANA name (<c>Asia/Aden</c>), as the phone reports it.</summary>
    public string TimeZone { get; private set; } = "UTC";

    public TimeOnly QuietHoursStart { get; private set; }

    public TimeOnly QuietHoursEnd { get; private set; }

    public bool SkillNotificationsEnabled { get; private set; } = true;

    public bool ReviewNotificationsEnabled { get; private set; } = true;

    public bool DailyMissionNotificationsEnabled { get; private set; } = true;

    public bool WeeklyFilmNotificationsEnabled { get; private set; } = true;

    public bool ProgressNotificationsEnabled { get; private set; } = true;

    /// <summary>What the phone's own settings last said; null until one has.</summary>
    public bool? SystemPermission { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public QuietHours Quiet => new(QuietHoursStart, QuietHoursEnd);

    public static NotificationPreferences Create(
        Guid userId, NotificationSettings settings, string timeZone, DateTimeOffset now, bool enabled = true) => new()
    {
        UserId = userId,
        NotificationsEnabled = enabled,
        PreferredTime = settings.DefaultPreferredTime,
        QuietHoursStart = new TimeOnly(settings.QuietFromHour, 0),
        QuietHoursEnd = new TimeOnly(settings.QuietUntilHour, 0),
        TimeZone = timeZone,
        UpdatedAt = now,
    };

    public bool Allows(NotificationType type) => NotificationsEnabled && type switch
    {
        NotificationType.SkillReady => SkillNotificationsEnabled,
        NotificationType.VocabularyReview => ReviewNotificationsEnabled,
        NotificationType.DailyMission => DailyMissionNotificationsEnabled,
        NotificationType.WeeklyFilm => WeeklyFilmNotificationsEnabled,
        _ => ProgressNotificationsEnabled,
    };

    public void Change(
        bool enabled, PreferredTime time, TimeOnly quietFrom, TimeOnly quietUntil,
        bool skill, bool review, bool mission, bool film, bool progress, DateTimeOffset now)
    {
        NotificationsEnabled = enabled;
        PreferredTime = time;
        QuietHoursStart = quietFrom;
        QuietHoursEnd = quietUntil;
        SkillNotificationsEnabled = skill;
        ReviewNotificationsEnabled = review;
        DailyMissionNotificationsEnabled = mission;
        WeeklyFilmNotificationsEnabled = film;
        ProgressNotificationsEnabled = progress;
        UpdatedAt = now;
    }

    /// <summary>The learner travelled, or their phone was set right.</summary>
    public void MoveTo(string timeZone, DateTimeOffset now)
    {
        if (TimeZone == timeZone) return;
        TimeZone = timeZone;
        UpdatedAt = now;
    }

    /// <summary>True when the phone's answer is not the one it last gave.</summary>
    public bool ReportPermission(bool allowed, DateTimeOffset now)
    {
        if (SystemPermission == allowed) return false;
        SystemPermission = allowed;
        UpdatedAt = now;
        return true;
    }
}

/// <summary>
/// One way of saying one thing, in one language.
/// </summary>
/// <remarks>
/// Text in a table and not in the app, so a sentence that does not work can be
/// changed today instead of in the next release. Two active rows for the same
/// situation and language are a comparison: learners are split between them and
/// each log row says which one it used.
/// </remarks>
public class NotificationCampaign
{
    public const int MaxTitle = 80;
    public const int MaxBody = 180;

    private NotificationCampaign() { } // EF Core

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public string CampaignName { get; private set; } = string.Empty;

    public NotificationType NotificationType { get; private set; }

    public NotificationSituation Situation { get; private set; }

    /// <summary><c>ar</c> or <c>en</c>.</summary>
    public string Language { get; private set; } = "ar";

    public string TitleTemplate { get; private set; } = string.Empty;

    public string BodyTemplate { get; private set; } = string.Empty;

    public string DeepLink { get; private set; } = string.Empty;

    public bool IsActive { get; private set; } = true;

    public DateTimeOffset CreatedAt { get; private set; }

    public static NotificationCampaign Create(
        string name, NotificationSituation situation, string language, string title, string body,
        DateTimeOffset now) => new()
    {
        CampaignName = name.Trim(),
        NotificationType = situation.Info().Type,
        Situation = situation,
        Language = language,
        TitleTemplate = title.Trim(),
        BodyTemplate = body.Trim(),
        DeepLink = situation.Info().DeepLink,
        CreatedAt = now,
    };

    public void Edit(string title, string body, bool active) =>
        (TitleTemplate, BodyTemplate, IsActive) = (title.Trim(), body.Trim(), active);
}

/// <summary>One notification to one learner, from the plan to the tap.</summary>
/// <remarks>
/// The phone fires these itself, usually offline (ADR-076). So the row is
/// written when the phone is given the notification, and everything after that
/// is what the clock or the phone says about it. Status only ever moves
/// forward: a delivery reported after the tap does not undo the tap.
/// </remarks>
public class NotificationLog
{
    private NotificationLog() { } // EF Core

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid UserId { get; private set; }

    public Guid? CampaignId { get; private set; }

    public NotificationType NotificationType { get; private set; }

    public NotificationSituation Situation { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public string Body { get; private set; } = string.Empty;

    public string DeepLink { get; private set; } = string.Empty;

    public Guid? RelatedWordId { get; private set; }

    public SkillType? RelatedSkill { get; private set; }

    public Guid? DailyMissionId { get; private set; }

    /// <summary>
    /// The learning duty this is about, by name. Unique per learner among the
    /// notifications that were not taken back, so the same duty is never
    /// announced twice whatever asked for it.
    /// </summary>
    public string DutyKey { get; private set; } = string.Empty;

    public NotificationStatus Status { get; private set; } = NotificationStatus.Scheduled;

    public DateTimeOffset ScheduledAt { get; private set; }

    public DateTimeOffset? SentAt { get; private set; }

    public DateTimeOffset? DeliveredAt { get; private set; }

    public DateTimeOffset? OpenedAt { get; private set; }

    public string? FailureReason { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static NotificationLog Schedule(
        Guid userId, NotificationCampaign campaign, string title, string body, string deepLink,
        string dutyKey, DateTimeOffset at, Guid? wordId, SkillType? skill, Guid? missionId, DateTimeOffset now) => new()
    {
        UserId = userId,
        CampaignId = campaign.Id,
        NotificationType = campaign.NotificationType,
        Situation = campaign.Situation,
        Title = title,
        Body = body,
        DeepLink = deepLink,
        DutyKey = dutyKey,
        ScheduledAt = at,
        RelatedWordId = wordId,
        RelatedSkill = skill,
        DailyMissionId = missionId,
        CreatedAt = now,
    };

    /// <summary>The same notification, said with today's numbers.</summary>
    public void Reword(NotificationCampaign campaign, string title, string body, Guid? wordId, Guid? missionId)
    {
        if (Status != NotificationStatus.Scheduled) return;
        (CampaignId, Title, Body, RelatedWordId, DailyMissionId) =
            (campaign.Id, title, body, wordId, missionId ?? DailyMissionId);
    }

    public bool Send()
    {
        if (Status != NotificationStatus.Scheduled) return false;
        Status = NotificationStatus.Sent;
        SentAt = ScheduledAt;
        return true;
    }

    public bool Deliver(DateTimeOffset now)
    {
        if (DeliveredAt is not null) return false;
        SentAt ??= Settle(ScheduledAt, now);
        DeliveredAt = Settle(ScheduledAt, now);
        FailureReason = null;
        if (Status != NotificationStatus.Opened) Status = NotificationStatus.Delivered;
        return true;
    }

    public bool Open(DateTimeOffset at, DateTimeOffset now)
    {
        if (OpenedAt is not null) return false;
        SentAt ??= Settle(ScheduledAt, now);
        // It was read, so it arrived, whether or not the phone ever said so.
        DeliveredAt ??= Settle(ScheduledAt, now);
        OpenedAt = Settle(at, now);
        FailureReason = null;
        Status = NotificationStatus.Opened;
        return true;
    }

    public bool Fail(string reason)
    {
        // Something that arrived did not fail, whatever is reported later.
        if (Status is not (NotificationStatus.Scheduled or NotificationStatus.Sent)) return false;
        Status = NotificationStatus.Failed;
        SentAt = null;
        FailureReason = reason.Length <= 48 ? reason : reason[..48];
        return true;
    }

    public bool Cancel()
    {
        if (Status != NotificationStatus.Scheduled) return false;
        Status = NotificationStatus.Cancelled;
        return true;
    }

    /// <summary>
    /// A time the phone named, held between the notification's own time and
    /// now. The phone's clock can be anything; the order of events cannot.
    /// </summary>
    private DateTimeOffset Settle(DateTimeOffset at, DateTimeOffset now) =>
        at < ScheduledAt && ScheduledAt <= now ? ScheduledAt : at > now ? now : at;
}

/// <summary>One thing that happened to a notification, or because of it.</summary>
public class NotificationEvent
{
    private NotificationEvent() { } // EF Core

    /// <summary>
    /// Derived from what happened (<see cref="IdOf"/>), so a report sent twice
    /// is stored once.
    /// </summary>
    public Guid Id { get; private set; }

    public Guid NotificationId { get; private set; }

    public Guid UserId { get; private set; }

    public NotificationEventType EventType { get; private set; }

    public DateTimeOffset Timestamp { get; private set; }

    /// <summary>The skill session, review or film a practice event is about.</summary>
    public Guid? SubjectId { get; private set; }

    /// <summary>Flags and short identifiers. JSON object.</summary>
    public string? EventProperties { get; private set; }

    public static Guid IdOf(NotificationEventType type, Guid notificationId, Guid? subjectId = null) =>
        subjectId is { } s
            ? AnalyticsEventId.From(type.ToString(), notificationId, s)
            : AnalyticsEventId.From(type.ToString(), notificationId);

    public static NotificationEvent Record(
        Guid notificationId, Guid userId, NotificationEventType type, DateTimeOffset at,
        Guid? subjectId = null, string? properties = null) => new()
    {
        Id = IdOf(type, notificationId, subjectId),
        NotificationId = notificationId,
        UserId = userId,
        EventType = type,
        Timestamp = at,
        SubjectId = subjectId,
        EventProperties = properties,
    };
}
