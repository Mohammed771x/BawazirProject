using WordOs.Domain.Rewards;

namespace WordOs.Domain.Tests;

/// <summary>What a reward asks for, what it is worth, and which settings are refused (ADR-151).</summary>
public class RewardRulesTests
{
    private static readonly DateTimeOffset Joined = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    private static RewardFacts Facts(int daysIn, params (RewardMetric Metric, int[] Days)[] done) => new(
        Joined, Joined.AddDays(daysIn),
        done.ToDictionary(d => d.Metric, d => d.Days.Select(day => Joined.AddDays(day))));

    [Fact]
    public void A_count_is_met_on_the_day_its_last_one_was_done()
    {
        var facts = Facts(9, (RewardMetric.ActiveWords, [8, 2, 5]));
        Assert.Equal(new Standing(3, 3, Joined.AddDays(8), true), facts.Against(RewardMetric.ActiveWords, 3));
        Assert.Equal(Joined.AddDays(2), facts.Against(RewardMetric.ActiveWords, 1).ReachedAt);
        var short1 = facts.Against(RewardMetric.ActiveWords, 5);
        Assert.Equal((3, 2, false, true), (short1.Value, short1.Remaining, short1.Met, short1.Possible));
        Assert.Equal((0, 1), (facts.Against(RewardMetric.WordsAdded, 1).Value, facts.Against(RewardMetric.WordsAdded, 1).Remaining));
    }

    [Theory]
    [InlineData(29, 40, true, true)]   // in time, asked later
    [InlineData(30, 40, true, true)]   // on the last day
    [InlineData(31, 40, false, false)] // a day late, and never again
    [InlineData(99, 12, false, true)]  // not yet, with time left
    [InlineData(99, 31, false, false)] // not yet, and too late
    public void The_first_word_in_time_is_met_or_missed(int activatedOn, int asked, bool met, bool possible)
    {
        var facts = Facts(asked, (RewardMetric.ActiveWords, activatedOn <= asked ? [activatedOn] : []));
        var s = facts.Against(RewardMetric.FirstActiveWithinDays, 30);
        Assert.Equal((met, possible), (s.Met, s.Possible));
    }

    [Fact]
    public void A_limited_time_reward_counts_only_what_was_done_in_its_time()
    {
        var facts = Facts(20, (RewardMetric.LearningDays, [1, 5, 6, 9, 15]));
        Assert.Equal(3, facts.Against(RewardMetric.LearningDays, 4, Joined.AddDays(5), Joined.AddDays(10)).Value);
        Assert.False(facts.Against(RewardMetric.LearningDays, 4, Joined.AddDays(5), Joined.AddDays(10)).Possible);
        Assert.True(facts.Against(RewardMetric.LearningDays, 4, Joined.AddDays(5), Joined.AddDays(30)).Met);
    }

    private static RewardRank Rank(string key, bool active, params (RewardMetric Metric, int Target)[] asks) =>
        new(key, key, key, 1, "#112233", active, 10, asks.Select(a => new Requirement(a.Metric, a.Target)).ToArray());

    [Fact]
    public void A_shield_needs_everything_it_asks_for_and_none_is_skipped()
    {
        RewardRank[] ranks =
        [
            Rank("ONE", true, (RewardMetric.WordsAdded, 1), (RewardMetric.LearningDays, 2)),
            Rank("OFF", false, (RewardMetric.WordsAdded, 99), (RewardMetric.LearningDays, 99)),
            Rank("TWO", true, (RewardMetric.WordsAdded, 2), (RewardMetric.ActiveWords, 1)),
        ];
        // Many words are not a shield.
        Assert.Empty(RewardLadder.Climb(ranks, Facts(9, (RewardMetric.WordsAdded, [1, 1, 1, 1, 1, 1, 1]))));
        // Enough for the second and not for the first is neither.
        Assert.Empty(RewardLadder.Climb(ranks, Facts(9, (RewardMetric.WordsAdded, [1, 2]), (RewardMetric.ActiveWords, [3]))));

        var climbed = RewardLadder.Climb(ranks, Facts(9,
            (RewardMetric.WordsAdded, [1, 2]), (RewardMetric.LearningDays, [1, 4]), (RewardMetric.ActiveWords, [8]))).ToList();
        Assert.Equal([("ONE", Joined.AddDays(4)), ("TWO", Joined.AddDays(8))], climbed.Select(c => (c.Rank.Key, c.At)));
    }

    [Fact]
    public void A_rank_once_reached_stays_whatever_the_team_changes_below_it()
    {
        RewardRank[] ranks = [Rank("ONE", true), Rank("NEW", true), Rank("TWO", true), Rank("THREE", true)];
        var (current, next) = RewardLadder.Position(ranks, new HashSet<string> { "ONE", "TWO", "GONE" });
        Assert.Equal(("TWO", "THREE"), (current?.Key, next?.Key));
        Assert.Equal((null, "ONE"), (RewardLadder.Position(ranks, new HashSet<string>()).Current, RewardLadder.Position(ranks, new HashSet<string>()).Next?.Key));
        Assert.Null(RewardLadder.Position(ranks, new HashSet<string> { "THREE" }).Next);
    }

    [Fact]
    public void A_campaign_multiplies_what_was_done_during_it_and_the_best_one_counts()
    {
        var (from, to) = (new DateOnly(2026, 12, 5), new DateOnly(2026, 12, 7));
        var settings = new RewardSettings
        {
            Campaigns =
            [
                new("ALL", "أ", "a", from, to, 1.5, true, []),
                new("READ", "ب", "b", from, to, 3, true, [XpReason.SkillPassed]),
                new("OFF", "ج", "c", from, to, 9, false, []),
            ],
        };
        Assert.Equal((30, 10, "READ"), settings.Worth(XpReason.SkillPassed, to));
        Assert.Equal((75, 50, "ALL"), settings.Worth(XpReason.WordActivated, from));
        Assert.Equal((10, 10, null), settings.Worth(XpReason.SkillPassed, to.AddDays(1)));
        Assert.Equal((10, 10, null), (settings with { CampaignsEnabled = false }).Worth(XpReason.SkillPassed, to));
        Assert.Null((settings with { Xp = [new(XpReason.SkillPassed, 10, Enabled: false)] }).Worth(XpReason.SkillPassed, to));
    }

    [Fact]
    public void The_settings_it_ships_with_are_valid() => Assert.Empty(new RewardSettings().Problems());

    [Fact]
    public void Settings_that_would_break_the_ladder_are_refused()
    {
        var ok = new RewardSettings();
        void Refused(RewardSettings s, string field) => Assert.Contains(field, s.Problems().Keys);

        Refused(ok with { ConsistentWeekDays = 8 }, "consistentWeekDays");
        Refused(ok with { Xp = [new(XpReason.SkillPassed, -1)] }, "xp");
        Refused(ok with { Xp = [new(XpReason.Shield, 5)] }, "xp");
        Refused(ok with { Shields = [Rank("WORDS_ONLY", true, (RewardMetric.WordsAdded, 5))] }, "shields");
        Refused(ok with { Shields = [ok.Shields[1], ok.Shields[0]] }, "shields"); // silver under bronze
        Refused(ok with { AvatarStages = ok.AvatarStages[1..] }, "avatarStages"); // nobody would have a character
        Refused(ok with { AvatarStages = [ok.AvatarStages[0] with { Look = 6 }] }, "avatarStages");
        Refused(ok with { Campaigns = [new("X1", "أ", "a", new(2026, 12, 9), new(2026, 12, 1), 2, true, [])] }, "campaigns");
        // A higher rank is only another row.
        Assert.Empty((ok with
        {
            Shields = [.. ok.Shields, ok.Shields[3] with { Key = "DIAMOND", Requirements = [new(RewardMetric.WordsAdded, 300), new(RewardMetric.ActiveWords, 150)] }],
        }).Problems());
    }
}
