using WordOs.Domain.Common;
using WordOs.Domain.Progress;
using WordOs.Domain.Sessions;

namespace WordOs.Domain.Tests;

/// <summary>Streaks, comparisons, badges and what an accuracy counts (ADR-148).</summary>
public class ProgressRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 21);
    private static readonly WordOsConfiguration Config = new();

    private static LearningStreak Streak(params int[] daysAgo) =>
        LearningStreak.Of(daysAgo.Select(n => Today.AddDays(-n)), Today);

    [Fact]
    public void No_learning_is_no_streak() => Assert.Equal(new LearningStreak(0, 0, false), Streak());

    [Fact]
    public void Today_counts_once_however_much_was_done() => Assert.Equal(new LearningStreak(1, 1, true), Streak(0, 0, 0));

    [Fact]
    public void A_day_that_is_not_over_does_not_end_a_streak() => Assert.Equal(new LearningStreak(3, 3, false), Streak(1, 2, 3));

    [Fact]
    public void A_missed_day_ends_it_and_the_longest_is_kept() => Assert.Equal(new LearningStreak(0, 4, false), Streak(2, 3, 4, 5, 9));

    [Fact]
    public void The_longest_may_be_an_older_run() => Assert.Equal(new LearningStreak(2, 3, true), Streak(0, 1, 5, 6, 7));

    [Fact]
    public void A_day_ahead_of_today_is_a_clock_and_not_a_day() => Assert.Equal(new LearningStreak(1, 1, true), Streak(0, -1));

    [Theory]
    [InlineData(0.80, 0.70, ProgressVerdict.Up)]
    [InlineData(0.70, 0.80, ProgressVerdict.Down)]
    [InlineData(0.71, 0.70, ProgressVerdict.Same)]
    public void A_week_is_better_worse_or_the_same(double now, double before, ProgressVerdict verdict) =>
        Assert.Equal(verdict, WeekComparison.Between("ACCURACY", now, before, 0.03, null).Verdict);

    [Fact]
    public void Too_little_to_compare_shows_no_figures_at_all()
    {
        var c = WeekComparison.Between("ACCURACY", 1, 0, 0.03, NotEnoughReason.FewAnswers);
        Assert.Equal((ProgressVerdict.NotEnough, (double?)null, (double?)null), (c.Verdict, c.Current, c.Previous));
    }

    [Fact]
    public void A_badge_is_the_highest_step_reached_and_the_next_one_waits()
    {
        Assert.Equal(new Milestone("X", 0, null, 1), Milestone.Of("X", 0, [10, 1, 25]));
        Assert.Equal(new Milestone("X", 12, 10, 25), Milestone.Of("X", 12, [10, 1, 25, 10]));
        Assert.Equal(new Milestone("X", 40, 25, null), Milestone.Of("X", 40, [1, 10, 25]));
    }

    // ── What an accuracy counts ──────────────────────────────────────────────

    private static SessionItem Play(SessionItem item, params string[] answers)
    {
        var session = SkillSession.Start(Guid.NewGuid(), SkillType.Reading, CefrLevel.B1, DateTimeOffset.UtcNow);
        session.AddItem(item);
        foreach (var (a, i) in answers.Select((a, i) => (a, i)))
        {
            item.SetAnswer(a);
            session.RecordAttempt(item, a == item.CorrectAnswer, Config, i);
        }
        return item;
    }

    private static SessionItem Question() => SessionItem.Comprehension("?", ["yes", "no"], "yes");
    private static SessionItem Word() => SessionItem.TargetWord(Guid.NewGuid(), "?", ["yes", "no"], "yes", null, null);
    private static SessionItem Sentence() =>
        SessionItem.WritingTask(Guid.NewGuid(), "Write", SessionPromptKey.WriteASentence, "yes");

    private static AnswerFigures Of(params SessionItem[] items) => AnswerFigures.From(items, Config.MaxAttemptsPerItem);

    [Fact]
    public void A_comprehension_question_answered_wrong_is_closed_and_not_right()
    {
        var item = Play(Question(), "no");
        Assert.True(item.IsCleared);
        Assert.Equal(new AnswerFigures(1, 1, 1, 0, 0, 0), Of(item));
        Assert.Equal(0, Of(item).OverallAccuracy);
    }

    [Fact]
    public void A_word_rescued_is_right_once_out_of_its_tries()
    {
        var figures = Of(Play(Word(), "no", "yes"));
        Assert.Equal(new AnswerFigures(1, 2, 1, 0, 1, 1), figures);
        Assert.Equal((0, 0.5, 1), (figures.FirstAttemptAccuracy, figures.OverallAccuracy, figures.RetryRate));
    }

    [Fact]
    public void The_last_try_may_be_right_or_wrong()
    {
        Assert.Equal(1, Of(Play(Word(), "no", "no", "yes")).Right);
        var lost = Play(Word(), "no", "no", "no");
        Assert.True(lost.IsCleared);
        Assert.Equal(0, Of(lost).Right);
    }

    [Fact]
    public void A_sentence_is_right_when_it_ended_before_its_tries_ran_out()
    {
        var item = Sentence();
        var session = SkillSession.Start(Guid.NewGuid(), SkillType.Writing, CefrLevel.B1, DateTimeOffset.UtcNow);
        session.AddItem(item);
        item.SetAnswer("bad"); session.RecordAttempt(item, false, Config, 0);
        item.SetAnswer("a good sentence"); session.RecordAttempt(item, true, Config, 1);
        Assert.Equal(1, Of(item).Right);
    }

    [Fact]
    public void Nothing_answered_has_no_accuracy_rather_than_a_zero_one()
    {
        var none = Of(Question(), Word());
        Assert.Equal(default, none);
        Assert.Null(none.FirstAttemptAccuracy);
        Assert.Null(none.OverallAccuracy);
        Assert.Null(none.RetryRate);
        Assert.Null(default(DecisionFigures).PassRate);
    }
}
