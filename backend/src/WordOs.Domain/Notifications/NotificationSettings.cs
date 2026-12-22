namespace WordOs.Domain.Notifications;

/// <summary>Every tunable of the notifications, editable from the admin site (rule R3).</summary>
public sealed record NotificationSettings : Common.IOwnerSettings
{
    public const string SectionName = "Notifications";

    /// <summary>Off, no phone is given anything to show.</summary>
    public bool Enabled { get; init; } = true;

    // ── When ─────────────────────────────────────────────────────────────────
    public int MorningHour { get; init; } = 8;
    public int AfternoonHour { get; init; } = 14;
    public int EveningHour { get; init; } = 20;

    /// <summary>For a learner who has not chosen.</summary>
    public PreferredTime DefaultPreferredTime { get; init; } = PreferredTime.Evening;

    /// <summary>The quiet hours a new learner starts with, on their own clock.</summary>
    public int QuietFromHour { get; init; } = 22;
    public int QuietUntilHour { get; init; } = 7;

    /// <summary>
    /// How many days ahead the phone is given. It asks again whenever the app
    /// is opened, so this is also how long a learner who stops coming goes on
    /// hearing from us.
    /// </summary>
    public int HorizonDays { get; init; } = 7;

    // ── How often ────────────────────────────────────────────────────────────
    /// <summary>
    /// At the preferred time first; any more go to the later times of the day,
    /// and each must be about something else.
    /// </summary>
    public int MaxPerDay { get; init; } = 1;

    /// <summary>In any seven days.</summary>
    public int MaxPerWeek { get; init; } = 7;

    /// <summary>Days before another review notification.</summary>
    public int ReviewEveryDays { get; init; } = 3;

    /// <summary>Days before another progress notification.</summary>
    public int ProgressEveryDays { get; init; } = 3;

    // ── What it led to ───────────────────────────────────────────────────────
    /// <summary>Practice begun this long after a notification is credited to it.</summary>
    public int AttributionHours { get; init; } = 24;

    public int HourOf(PreferredTime time) => time switch
    {
        PreferredTime.Morning => MorningHour,
        PreferredTime.Afternoon => AfternoonHour,
        _ => EveningHour,
    };

    public IReadOnlyDictionary<string, string[]> Problems()
    {
        var problems = new Dictionary<string, string[]>();
        void Range(string field, int value, int min, int max)
        {
            if (value < min || value > max) problems[field] = [$"Must be between {min} and {max}."];
        }

        Range("morningHour", MorningHour, 0, 23);
        Range("afternoonHour", AfternoonHour, 0, 23);
        Range("eveningHour", EveningHour, 0, 23);
        Range("quietFromHour", QuietFromHour, 0, 23);
        Range("quietUntilHour", QuietUntilHour, 0, 23);
        // iOS keeps 64 pending notifications an app: 14 days of three is 42.
        Range("horizonDays", HorizonDays, 1, 14);
        Range("maxPerDay", MaxPerDay, 1, 3);
        Range("maxPerWeek", MaxPerWeek, 1, 21);
        Range("reviewEveryDays", ReviewEveryDays, 1, 30);
        Range("progressEveryDays", ProgressEveryDays, 1, 30);
        Range("attributionHours", AttributionHours, 1, 168);

        if (!Enum.IsDefined(DefaultPreferredTime)) problems["defaultPreferredTime"] = ["Unknown time."];
        if (!(MorningHour < AfternoonHour && AfternoonHour < EveningHour))
            problems.TryAdd("afternoonHour", ["Morning, afternoon and evening must be in that order."]);
        return problems;
    }
}

/// <summary>Hours of the day nothing may arrive in, on the learner's own clock.</summary>
/// <remarks>Usually crosses midnight. The same hour twice means there are none.</remarks>
public readonly record struct QuietHours(TimeOnly From, TimeOnly Until)
{
    public bool Contains(TimeOnly at) =>
        From == Until ? false
        : From < Until ? at >= From && at < Until
        : at >= From || at < Until;
}
