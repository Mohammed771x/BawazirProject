namespace WordOs.Domain.Rewards;

/// <summary>
/// One achievement a learner can unlock: a metric, a number, and its words.
/// </summary>
/// <remarks>
/// A row, so the team adds, words, times and switches achievements without a
/// deploy. Never deleted, because a learner may hold it.
/// </remarks>
public class AchievementDefinition
{
    private AchievementDefinition() { } // EF Core

    public string Key { get; private set; } = string.Empty;

    public AchievementCategory Category { get; private set; }

    public RewardMetric Metric { get; private set; }

    public int Threshold { get; private set; }

    public string TitleAr { get; private set; } = string.Empty;
    public string TitleEn { get; private set; } = string.Empty;
    public string DescriptionAr { get; private set; } = string.Empty;
    public string DescriptionEn { get; private set; } = string.Empty;

    /// <summary>Points on unlocking; what was given is kept with the learner's own row.</summary>
    public int Xp { get; private set; }

    public bool Active { get; private set; } = true;

    public int SortOrder { get; private set; }

    /// <summary>First and last day of a limited-time achievement. Only what is done between them counts.</summary>
    public DateOnly? StartsOn { get; private set; }
    public DateOnly? EndsOn { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public sealed record Content(
        AchievementCategory Category, RewardMetric Metric, int Threshold, string TitleAr, string TitleEn,
        string DescriptionAr, string DescriptionEn, int Xp, bool Active, int SortOrder, DateOnly? StartsOn, DateOnly? EndsOn)
    {
        public IReadOnlyDictionary<string, string[]> Problems()
        {
            var problems = new Dictionary<string, string[]>();
            if (!Enum.IsDefined(Category)) problems["category"] = ["Unknown category."];
            if (!Enum.IsDefined(Metric)) problems["metric"] = ["Unknown metric."];
            if (Threshold is < 1 or > 1_000_000) problems["threshold"] = ["Must be between 1 and 1000000."];
            if (Xp is < 0 or > 100_000) problems["xp"] = ["Must be between 0 and 100000."];
            void Text(string field, string? value, int max)
            {
                if (value?.Trim().Length is not > 0 || value.Trim().Length > max) problems[field] = [$"Between 1 and {max} characters."];
            }
            Text("titleAr", TitleAr, 80);
            Text("titleEn", TitleEn, 80);
            Text("descriptionAr", DescriptionAr, 200);
            Text("descriptionEn", DescriptionEn, 200);
            if (StartsOn > EndsOn) problems["endsOn"] = ["Must not be before the first day."];
            return problems;
        }
    }

    public static AchievementDefinition Create(string key, Content content, Guid? by, DateTimeOffset now)
    {
        var created = new AchievementDefinition { Key = key };
        created.Replace(content, by, now);
        return created;
    }

    public void Replace(Content c, Guid? by, DateTimeOffset now)
    {
        (Category, Metric, Threshold, Xp, Active, SortOrder, StartsOn, EndsOn) =
            (c.Category, c.Metric, c.Threshold, c.Xp, c.Active, c.SortOrder, c.StartsOn, c.EndsOn);
        (TitleAr, TitleEn, DescriptionAr, DescriptionEn) =
            (c.TitleAr.Trim(), c.TitleEn.Trim(), c.DescriptionAr.Trim(), c.DescriptionEn.Trim());
        (UpdatedBy, UpdatedAt) = (by, now);
    }
}

/// <summary>An achievement a learner unlocked. One row each, by a unique index, and never removed.</summary>
public class UserAchievement
{
    private UserAchievement() { } // EF Core

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid UserId { get; private set; }

    public string AchievementKey { get; private set; } = string.Empty;

    /// <summary>When the learning that earned it was done.</summary>
    public DateTimeOffset UnlockedAt { get; private set; }

    /// <summary>When it was credited, which is what decides whether it is news.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    public static UserAchievement Unlock(Guid userId, string key, DateTimeOffset unlockedAt, DateTimeOffset now) =>
        new() { UserId = userId, AchievementKey = key, UnlockedAt = unlockedAt, CreatedAt = now };
}

/// <summary>
/// One grant of XP. Written once and never edited.
/// </summary>
/// <remarks>
/// <see cref="SourceKey"/> names the thing it was given for, and is unique for
/// the learner, so nothing can be paid for twice: not by a repeated request,
/// two phones at once, or a second run of the same calculation. The points are
/// what the rule said that day; changing the rule later changes no history.
/// </remarks>
public class XpTransaction
{
    private XpTransaction() { } // EF Core

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid UserId { get; private set; }

    public XpReason Reason { get; private set; }

    public string SourceKey { get; private set; } = string.Empty;

    public int Points { get; private set; }

    /// <summary>Before a campaign multiplied it.</summary>
    public int BasePoints { get; private set; }

    public string? Campaign { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static XpTransaction Grant(
        Guid userId, XpReason reason, string sourceKey, int points, int basePoints, string? campaign,
        DateTimeOffset occurredAt, DateTimeOffset now) => new()
    {
        UserId = userId, Reason = reason, SourceKey = sourceKey, Points = points, BasePoints = basePoints,
        Campaign = campaign, OccurredAt = occurredAt, CreatedAt = now,
    };
}

/// <summary>A shield or an avatar stage a learner reached, and when. The history of both ladders.</summary>
public class RewardStep
{
    private RewardStep() { } // EF Core

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid UserId { get; private set; }

    public RewardTrack Track { get; private set; }

    public string RankKey { get; private set; } = string.Empty;

    public DateTimeOffset ReachedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static RewardStep Reach(Guid userId, RewardTrack track, string key, DateTimeOffset at, DateTimeOffset now) =>
        new() { UserId = userId, Track = track, RankKey = key, ReachedAt = at, CreatedAt = now };
}

/// <summary>
/// Where a learner stands: total XP, shield and avatar stage.
/// </summary>
/// <remarks>
/// A summary of the three tables above, kept so the admin site and the hub can
/// read one row. It can be rebuilt from them at any time.
/// </remarks>
public class RewardProfile
{
    private RewardProfile() { } // EF Core

    public Guid UserId { get; private set; }

    public int TotalXp { get; private set; }

    public string? Shield { get; private set; }

    public DateTimeOffset? ShieldReachedAt { get; private set; }

    public string? AvatarStage { get; private set; }

    public DateTimeOffset? AvatarReachedAt { get; private set; }

    /// <summary>Everything credited up to here has been shown to the learner.</summary>
    public DateTimeOffset? CelebratedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static RewardProfile Start(Guid userId, DateTimeOffset now) => new() { UserId = userId, CreatedAt = now, UpdatedAt = now };

    public void Stand(int totalXp, RewardStep? shield, RewardStep? avatar, DateTimeOffset now)
    {
        if ((TotalXp, Shield, AvatarStage) == (totalXp, shield?.RankKey, avatar?.RankKey)) return;
        (TotalXp, Shield, ShieldReachedAt) = (totalXp, shield?.RankKey, shield?.ReachedAt);
        (AvatarStage, AvatarReachedAt, UpdatedAt) = (avatar?.RankKey, avatar?.ReachedAt, now);
    }

    /// <summary>Never backwards: an old phone's late answer must not bring a celebration back.</summary>
    public void Celebrated(DateTimeOffset upTo)
    {
        if (CelebratedAt is null || upTo > CelebratedAt) CelebratedAt = upTo;
    }
}
