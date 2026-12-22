using System.Text.RegularExpressions;

namespace WordOs.Domain.Rewards;

/// <summary>The points of one kind of learning, and whether it gives any.</summary>
public sealed record XpRule(XpReason Reason, int Points, bool Enabled = true);

/// <summary>A window in which some XP counts for more.</summary>
/// <param name="From">First reporting day, included.</param>
/// <param name="To">Last reporting day, included.</param>
/// <param name="Reasons">What it applies to; empty for every kind of learning.</param>
public sealed record RewardCampaign(
    string Key, string NameAr, string NameEn, DateOnly From, DateOnly To, double Multiplier, bool Active, XpReason[] Reasons)
{
    public bool Covers(XpReason reason, DateOnly day) =>
        Active && day >= From && day <= To && (Reasons.Length == 0 || Reasons.Contains(reason));
}

/// <summary>
/// Every tunable of the reward system, editable from the admin site (ADR-151).
/// </summary>
/// <remarks>
/// Rule R3. Nothing in the pipeline reads any of it, so no value here can move
/// a word, a gap or a level. Achievements are rows of their own
/// (<see cref="AchievementDefinition"/>), because they have a history to keep.
/// </remarks>
public sealed partial record RewardSettings
{
    public const string SectionName = "Rewards";

    // ── The switches ─────────────────────────────────────────────────────────
    //
    // Off hides a part from every learner and gives nothing for it. What was
    // earned is kept, and what is done meanwhile is credited when it comes back.
    public bool Enabled { get; init; } = true;
    public bool XpEnabled { get; init; } = true;
    public bool AchievementsEnabled { get; init; } = true;
    public bool ShieldsEnabled { get; init; } = true;
    public bool AvatarEnabled { get; init; } = true;
    public bool CampaignsEnabled { get; init; } = true;

    /// <summary>Whether an achievement, a shield or an avatar stage gives its own points.</summary>
    public bool MilestoneXpEnabled { get; init; } = true;

    public AchievementCategory[] DisabledCategories { get; init; } = [];

    // ── What counts ──────────────────────────────────────────────────────────
    /// <summary>
    /// Learning days that make a week consistent. The same for everyone: a
    /// learner's own weekly goal is theirs to lower, and a reward may not be.
    /// </summary>
    public int ConsistentWeekDays { get; init; } = 4;

    /// <summary>Milestones listed under "coming up".</summary>
    public int UpcomingCount { get; init; } = 4;

    // ── The values ───────────────────────────────────────────────────────────
    public XpRule[] Xp { get; init; } =
    [
        new(XpReason.SkillPassed, 10),
        new(XpReason.WordActivated, 50),
        new(XpReason.DailyMission, 20),
        new(XpReason.WeeklyReview, 30),
        new(XpReason.WeeklyFilm, 40),
        new(XpReason.ConsistentWeek, 50),
    ];

    public RewardRank[] Shields { get; init; } =
    [
        new("BRONZE", "الدرع البرونزي", "Bronze Shield", 1, "#B87333", true, 50,
        [
            new(RewardMetric.WordsAdded, 5), new(RewardMetric.SkillsCompleted, 10), new(RewardMetric.LearningDays, 3),
        ]),
        new("SILVER", "الدرع الفضي", "Silver Shield", 2, "#8E9BAE", true, 150,
        [
            new(RewardMetric.WordsAdded, 20), new(RewardMetric.ActiveWords, 5), new(RewardMetric.SkillsCompleted, 50),
            new(RewardMetric.LearningDays, 10), new(RewardMetric.ConsistentWeeks, 1),
        ]),
        new("GOLD", "الدرع الذهبي", "Gold Shield", 3, "#E0A100", true, 400,
        [
            new(RewardMetric.WordsAdded, 50), new(RewardMetric.ActiveWords, 20), new(RewardMetric.SkillsCompleted, 160),
            new(RewardMetric.LearningDays, 30), new(RewardMetric.ConsistentWeeks, 4),
        ]),
        new("PLATINUM", "الدرع البلاتيني", "Platinum Shield", 4, "#3FA7B5", true, 1000,
        [
            new(RewardMetric.WordsAdded, 100), new(RewardMetric.ActiveWords, 50), new(RewardMetric.SkillsCompleted, 350),
            new(RewardMetric.LearningDays, 60), new(RewardMetric.ConsistentWeeks, 8),
        ]),
    ];

    public RewardRank[] AvatarStages { get; init; } =
    [
        new("BEGINNER", "المبتدئ", "Beginner", 1, "#8A7CF0", true, 0, []),
        new("DEVELOPING", "الصاعد", "Developing", 2, "#3B9EDB", true, 30,
            [new(RewardMetric.SkillsCompleted, 15), new(RewardMetric.LearningDays, 4)]),
        new("ADVANCED", "المتقدّم", "Advanced", 3, "#1FA187", true, 100,
            [new(RewardMetric.ActiveWords, 3), new(RewardMetric.SkillsCompleted, 40), new(RewardMetric.LearningDays, 8)]),
        new("EXPERT", "الخبير", "Expert", 4, "#D9822B", true, 300,
            [new(RewardMetric.ActiveWords, 15), new(RewardMetric.SkillsCompleted, 120), new(RewardMetric.LearningDays, 25)]),
        new("MASTER", "سيّد المفردات", "Vocabulary Master", 5, "#E0A100", true, 1000,
            [new(RewardMetric.ActiveWords, 75), new(RewardMetric.SkillsCompleted, 450), new(RewardMetric.LearningDays, 50)]),
    ];

    public RewardCampaign[] Campaigns { get; init; } = [];

    // ── Reading them ─────────────────────────────────────────────────────────

    public bool Offers(AchievementCategory category) =>
        Enabled && AchievementsEnabled && !DisabledCategories.Contains(category);

    /// <summary>What one finished piece of learning is worth, or null for nothing.</summary>
    /// <param name="day">The day it happened, which is what a campaign is about, and not the day it was credited.</param>
    public (int Points, int Base, string? Campaign)? Worth(XpReason reason, DateOnly day)
    {
        if (Xp.FirstOrDefault(r => r.Reason == reason) is not { Enabled: true, Points: > 0 } rule) return null;
        var best = CampaignsEnabled
            ? Campaigns.Where(c => c.Covers(reason, day)).MaxBy(c => c.Multiplier) : null;
        return best is null
            ? (rule.Points, rule.Points, null)
            : ((int)Math.Round(rule.Points * best.Multiplier, MidpointRounding.AwayFromZero), rule.Points, best.Key);
    }

    private static readonly XpReason[] Milestones = [XpReason.Achievement, XpReason.Shield, XpReason.Avatar];

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex HexColor();

    [GeneratedRegex("^[A-Z][A-Z0-9_]{1,39}$")]
    private static partial Regex KeyFormat();

    public static bool IsKey(string? key) => key is not null && KeyFormat().IsMatch(key);

    /// <summary>What is wrong with these values, by field; empty when nothing is.</summary>
    public IReadOnlyDictionary<string, string[]> Problems()
    {
        var problems = new Dictionary<string, string[]>();
        void Require(bool ok, string field, string message)
        {
            if (!ok) problems.TryAdd(field, [message]);
        }

        Require(ConsistentWeekDays is >= 1 and <= 7, "consistentWeekDays", "Must be between 1 and 7.");
        Require(UpcomingCount is >= 1 and <= 10, "upcomingCount", "Must be between 1 and 10.");
        Require(DisabledCategories?.All(Enum.IsDefined) == true, "disabledCategories", "Unknown category.");

        Require(Xp is not null && Xp.All(r => r is not null && Enum.IsDefined(r.Reason) && !Milestones.Contains(r.Reason)
                    && r.Points is >= 0 and <= 10_000) && Xp.DistinctBy(r => r.Reason).Count() == Xp.Length,
            "xp", "One rule for each kind of learning, worth 0 to 10000.");

        Ladder("shields", Shields, startsReached: false);
        Ladder("avatarStages", AvatarStages, startsReached: true);

        Require(Campaigns is not null && Campaigns.Length <= 50 && Campaigns.All(c => c is not null && IsKey(c.Key) && Named(c.NameAr, c.NameEn)
                    && c.From <= c.To && c.Multiplier is >= 1 and <= 10 && c.Reasons?.All(r => Enum.IsDefined(r) && !Milestones.Contains(r)) == true)
                && Campaigns.DistinctBy(c => c.Key).Count() == Campaigns.Length,
            "campaigns", "Each campaign needs its own key, two names, dates in order and a multiplier from 1 to 10.");
        return problems;

        void Ladder(string field, RewardRank[]? ranks, bool startsReached)
        {
            if (ranks is null || ranks.Length is 0 or > 20 || ranks.Any(r => r is null || r.Requirements is null || r.Requirements.Any(q => q is null)))
            {
                Require(false, field, "Between 1 and 20 ranks.");
                return;
            }
            Require(ranks.All(r => IsKey(r.Key)) && ranks.DistinctBy(r => r.Key).Count() == ranks.Length, field, "Each rank needs its own key.");
            Require(ranks.All(r => Named(r.NameAr, r.NameEn) && r.Look is >= 1 and <= 5 && r.Color is not null && HexColor().IsMatch(r.Color)
                && r.Xp is >= 0 and <= 100_000), field, "Each rank needs two names, a look from 1 to 5, a colour and its points.");
            // A rank reached by a date and not by a number cannot be "a bit more than the last".
            Require(ranks.SelectMany(r => r.Requirements).All(q => Enum.IsDefined(q.Metric)
                && q.Metric != RewardMetric.FirstActiveWithinDays && q.Target is >= 1 and <= 1_000_000)
                && ranks.All(r => r.Requirements.DistinctBy(q => q.Metric).Count() == r.Requirements.Length), field, "Unknown or repeated requirement.");
            Require(startsReached
                    ? ranks.FirstOrDefault(r => r.Active)?.Requirements.Length == 0
                    : ranks.All(r => r.Requirements.Length >= 2),
                field, startsReached ? "The first stage is everyone's and asks for nothing." : "A shield asks for at least two different things.");

            // Asking less than the rank below would hand both over at once.
            var ladder = ranks.Where(r => r.Active).ToList();
            for (var i = 1; i < ladder.Count; i++)
            {
                var (below, rank) = (ladder[i - 1], ladder[i]);
                Require(rank.Requirements.Length > 0 && below.Requirements.All(b =>
                        rank.Requirements.FirstOrDefault(q => q.Metric == b.Metric) is not { } q || q.Target >= b.Target),
                    field, $"{rank.Key} may not ask for less than {below.Key}.");
            }
        }

        static bool Named(string? ar, string? en) => ar?.Trim().Length is > 0 and <= 60 && en?.Trim().Length is > 0 and <= 60;
    }
}
