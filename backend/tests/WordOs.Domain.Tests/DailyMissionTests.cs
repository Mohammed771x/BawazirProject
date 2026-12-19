using WordOs.Domain.Common;
using WordOs.Domain.Missions;

namespace WordOs.Domain.Tests;

/// <summary>Choosing words for reinforcement, and a mission's arithmetic (ADR-145).</summary>
public class DailyMissionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 9, 0, 0, TimeSpan.Zero);
    private static readonly DailyMissionSettings Settings = new();

    private static WordEvidence Evidence(
        int incorrect, int attempts, int? first = null, int firstCorrect = 0, int recent = 0,
        DateTimeOffset? cooldown = null, bool? lastRound = null) =>
        new(Guid.NewGuid(), Now.AddDays(-30), attempts, incorrect, first ?? attempts, firstCorrect, recent,
            Retries: 0, LastRecalledAt: null, LastReinforcedCorrect: lastRound, CooldownUntil: cooldown);

    [Fact]
    public void Ten_mistakes_outrank_one()
    {
        var hard = Evidence(incorrect: 10, attempts: 14);
        var easier = Evidence(incorrect: 1, attempts: 2);
        var chosen = ReinforcementPolicy.Select([easier, hard], Settings, Now).Selected;
        Assert.Equal([hard.WordId, easier.WordId], chosen.Select(x => x.Evidence.WordId));
        Assert.All(chosen, x => Assert.InRange(x.Score, 0, 100));
    }

    [Fact]
    public void A_word_never_missed_is_never_chosen()
    {
        Assert.False(ReinforcementPolicy.IsDifficult(Evidence(0, 8, firstCorrect: 8), Settings));
    }

    [Fact]
    public void One_slip_in_a_good_history_is_not_difficulty()
    {
        Assert.False(ReinforcementPolicy.IsDifficult(Evidence(1, 9, first: 8, firstCorrect: 7), Settings));
    }

    [Fact]
    public void One_wrong_answer_is_too_little_to_judge_by()
    {
        Assert.False(ReinforcementPolicy.IsDifficult(Evidence(1, 1), Settings));
        Assert.True(ReinforcementPolicy.IsDifficult(Evidence(1, 1), Settings with { MinAttemptHistory = 1 }));
    }

    [Fact]
    public void Words_used_recently_give_way_to_the_next_hardest()
    {
        var used = Enumerable.Range(0, 10).Select(_ => Evidence(9, 10, cooldown: Now.AddDays(3))).ToList();
        var next = Enumerable.Range(0, 4).Select(_ => Evidence(5, 10)).ToList();
        var selection = ReinforcementPolicy.Select([.. used, .. next], Settings, Now);

        // Four, not ten: a short new list rather than yesterday's again.
        Assert.Equal(next.Select(x => x.WordId).Order(), selection.Selected.Select(x => x.Evidence.WordId).Order());
        Assert.Equal((14, 10), (selection.Difficult, selection.CoolingDown));
    }

    [Fact]
    public void A_word_returns_when_its_cooldown_is_over()
    {
        var word = Evidence(9, 10, cooldown: Now.AddMinutes(-1));
        Assert.Single(ReinforcementPolicy.Select([word], Settings, Now).Selected);
    }

    [Fact]
    public void Never_more_than_the_setting_and_the_same_history_gives_the_same_words()
    {
        var many = Enumerable.Range(0, 25).Select(i => Evidence(4 + i % 5, 12)).ToList();
        var once = ReinforcementPolicy.Select(many, Settings, Now).Selected.Select(x => x.Evidence.WordId).ToList();
        var again = ReinforcementPolicy.Select(many.AsEnumerable().Reverse(), Settings, Now).Selected
            .Select(x => x.Evidence.WordId);
        Assert.Equal(10, once.Count);
        Assert.Equal(once, again);
    }

    [Theory]
    [InlineData("2026-12-18", "2026-12-12", "2026-12-18")] // a Friday ends its week
    [InlineData("2026-12-19", "2026-12-19", "2026-12-25")] // a Saturday begins one
    [InlineData("2026-12-23", "2026-12-19", "2026-12-25")]
    public void A_learning_week_runs_saturday_to_friday(string day, string start, string end)
    {
        var week = LearningWeek.Containing(DateOnly.Parse(day), DayOfWeek.Saturday);
        Assert.Equal((DateOnly.Parse(start), DateOnly.Parse(end)), (week.Start, week.End));
    }

    [Fact]
    public void Progress_is_never_taken_back_when_the_day_changes_kind()
    {
        var mission = DailyMission.Create(Guid.NewGuid(), new(2026, 12, 19), 180, MissionType.SupplementalVocabularyReview, Now);
        var done = mission.Add(MissionItemType.ReinforcementWord, Guid.NewGuid(), Now);
        mission.Add(MissionItemType.ReinforcementWord, Guid.NewGuid(), Now);
        done.Complete(Now);
        mission.Recount(Now);
        Assert.Equal((2, 1, 50), (mission.TotalItems, mission.CompletedItems, mission.CompletionPercentage));

        mission.BecomeKind(MissionType.CoreSkillDuties, Now);
        mission.Add(MissionItemType.SkillDuty, Guid.NewGuid(), Now, SkillType.Reading);
        mission.Recount(Now);

        // The finished word still counts; the one not done is no longer asked for.
        Assert.Equal((2, 1, 50), (mission.TotalItems, mission.CompletedItems, mission.CompletionPercentage));
    }

    [Fact]
    public void Seven_of_eleven_is_63_and_only_everything_is_100()
    {
        var mission = DailyMission.Create(Guid.NewGuid(), new(2026, 12, 19), 180, MissionType.CoreSkillDuties, Now);
        var items = Enumerable.Range(0, 11)
            .Select(_ => mission.Add(MissionItemType.SkillDuty, Guid.NewGuid(), Now, SkillType.Reading)).ToList();
        foreach (var i in items.Take(7)) i.Complete(Now);
        Assert.False(mission.Recount(Now));
        Assert.Equal(63, mission.CompletionPercentage);

        foreach (var i in items.Skip(7)) i.Complete(Now);
        Assert.True(mission.Recount(Now));
        Assert.Equal((100, MissionStatus.Completed), (mission.CompletionPercentage, mission.Status));
        Assert.False(mission.Recount(Now)); // finished once, not on every look
    }

    [Fact]
    public void Settings_that_make_no_sense_are_named()
    {
        Assert.Empty(Settings.Problems());
        var bad = Settings with { ReinforcementWords = 0, LowAccuracy = double.NaN, Modes = [], Weights = new() { IncorrectAttempts = -1 } };
        Assert.Equal(["lowAccuracy", "modes", "reinforcementWords", "weights"], bad.Problems().Keys.Order());
    }
}
