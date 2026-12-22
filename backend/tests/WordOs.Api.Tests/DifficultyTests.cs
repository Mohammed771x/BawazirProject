using Microsoft.EntityFrameworkCore;
using WordOs.Api.Admin;
using WordOs.Api.Endpoints;
using WordOs.Domain.Sessions;
using WordOs.Infrastructure.Persistence;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Users;
using static WordOs.Domain.Analytics.AnalyticsEventNames;

namespace WordOs.Api.Tests;

public class DifficultyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly DifficultyOptions Small = new()
    {
        MinimumAttempts = 1, MinimumFirst = 1, MinimumActivities = 1, MinimumLearners = 1, MinimumTimed = 1,
    };
    private const string Opening = """{"studentLevel":"B1+","practice":false,"words":1,"itemType":"TARGET_WORD","exerciseTemplate":"t1"}""";
    private const string Answer = """{"itemType":"TARGET_WORD","exerciseTemplate":"t1","evaluationVersion":"v1"}""";
    private readonly List<AnalyticsEvent> _events = [];
    private readonly List<User> _users = Enumerable.Range(0, 5).Select(i => User.Register(
        $"u{i}@test.dev", "hash", $"U{i}", new WordOsConfiguration(), Now.AddDays(-40),
        phoneCountryCode: "967", phoneNumber: "770000001")).ToList();

    private record Exercise(Guid Id, Guid User, Guid Word, SkillType Skill, DateTimeOffset When);

    private Exercise Open(int user = 0, SkillType skill = SkillType.Reading, int hours = 2,
        string props = Opening, Guid? word = null)
    {
        var e = new Exercise(Guid.NewGuid(), _users[user].Id, word ?? Guid.NewGuid(), skill, Now.AddHours(-hours));
        Emit(e, PracticeStarted, props: props);
        return e;
    }

    private void Emit(Exercise e, string name, int? n = null, string? result = null, int? ms = null,
        string? props = null, string? version = "2.0", AnalyticsSource source = AnalyticsSource.Server) =>
        _events.Add(AnalyticsEvent.Create(e.User, name, source, e.When, e.When,
            sessionId: e.Id, wordId: e.Word, skill: e.Skill, attempt: n, result: result, durationMs: ms,
            contentLevel: "A2", appVersion: version, propsJson: props));

    private void Finish(Exercise e, bool passed = true, int n = 1)
    {
        Emit(e, passed ? SkillPassed : SkillFailed, n, passed ? "pass" : "fail");
        Emit(e, LearningSessionEnded, props: """{"outcome":"completed"}""");
    }

    private DifficultyReport Report(DifficultyOptions? options = null, IntelFilter? scope = null, DifficultyFilter? filter = null)
    {
        var data = new IntelDataset
        {
            Now = Now, Config = new(), Options = new AdminIntelOptions { Difficulty = options ?? Small },
            Learners = _users, Events = _events, Words = [], Sessions = [], Reviews = [], Activity = [],
            LevelChanges = [], Feedback = [],
        };
        return IntelDifficulty.Build(new IntelScope(data, scope ?? new IntelFilter()), filter ?? new());
    }

    [Fact]
    public void Server_events_retain_exercise_dimensions_without_answer_text_or_database_access()
    {
        using var db = new WordOsDbContext(new DbContextOptionsBuilder<WordOsDbContext>()
            .UseNpgsql("Host=localhost;Database=unused").Options);
        var user = _users[0].Id;
        var session = SkillSession.Start(user, SkillType.Writing, CefrLevel.B1, Now);
        var item = session.AddItem(SessionItem.WritingTask(Guid.NewGuid(), "private prompt",
            SessionPromptKey.WriteASentence, "private word"));
        ServerEvents.Add(db, user, PracticeStarted, Now, session.Id, skill: session.Skill,
            props: DifficultyEvidence.Opened(session, "B1", 1, false));
        DifficultyEvidence.Failed(db, session, item, Now, 8000, "fallback");
        ServerEvents.Attempt(db, session, item.Id, item.WordId, 1, 1, true, 9000, Now,
            DifficultyEvidence.Answer(session, item, false, DifficultyEvidence.Version("eval-2", "model")));
        _events.AddRange(db.AnalyticsEvents.Local);
        Assert.All(_events, e => Assert.DoesNotContain("private", e.PropsJson));
        var r = Assert.Single(Report(scope: new(Level: "B1", Skill: "WRITING")).Skills);
        Assert.Equal(1, r.Attempts);
        Assert.Equal(1, r.EvaluationErrors);
        Assert.Equal(9000d, r.AverageResponseMs);
        var group = Assert.Single(Report(filter: new(EvaluationVersion: "eval-2 · model")).Exercises);
        Assert.Equal(SessionPromptKey.WriteASentence.ToWire(), group.Template);
        Assert.Equal("WRITING_TASK", group.ExerciseType);
        Assert.Equal(0, group.EvaluationErrors);
    }

    [Fact]
    public void Counts_answers_and_exercises_separately_and_tracks_recovery()
    {
        var e = Open(hours: 50);
        Emit(e, SkillAttemptSubmitted, 1, "fail", 20000, Answer);
        Emit(e, SkillAttemptSubmitted, 2, "pass", 40000, Answer);
        Finish(e, false);
        var next = Open(word: e.Word);
        Emit(next, SkillRetryStarted, 2);
        Emit(next, SkillAttemptSubmitted, 1, "pass", 30000, Answer);
        Finish(next, n: 2);
        Emit(Open(), SessionAbandoned);
        Open(hours: 27);
        var report = Report();
        Assert.Equal(5, report.Skills.Length);
        var r = report.Skills.Single(s => s.Skill == "READING");
        Assert.Equal(4, r.Started);
        Assert.Equal(2, r.Completed);
        Assert.Equal(3, r.Attempts);
        Assert.Equal(.5, r.FirstAttemptAccuracy);
        Assert.Equal(2d / 3, r.OverallAccuracy);
        Assert.Equal(.25, r.PassRate);
        Assert.Equal(.5, r.RetryRate);
        Assert.Equal(.5, r.AbandonmentRate);
        Assert.Equal(30000d, r.AverageResponseMs);
        Assert.Equal(1d, r.AverageAttemptsPerCompletion);
        Assert.Equal(2d, r.AverageAttemptsPerWord);
        Assert.Equal(48d, r.AverageRecoveryHours);
        Assert.Equal(50d, r.Index);
        Assert.Equal("READING", Assert.Single(report.Ranking));
        Assert.Contains("slow", r.Flags);
        Assert.DoesNotContain("failure", r.Flags);
    }

    [Fact]
    public void Only_official_server_activity_counts_and_open_exercises_can_still_finish()
    {
        var practice = Open(props: """{"practice":true}""");
        Emit(practice, SkillAttemptSubmitted, 1, "pass", 4000, Answer);
        var active = Open(hours: 48);
        Emit(active with { When = Now }, SkillAttemptSubmitted, 1, "fail", 0, Answer);
        Emit(active, SkillAttemptSubmitted, 2, "pass", 500, Answer, source: AnalyticsSource.Client);
        Emit(Open(), LearningSessionEnded, props: """{"outcome":"replaced"}""");
        var missing = Open(props: """{"words":2}""");
        Emit(missing, SkillAttemptSubmitted, 1, "pass", 600001, Answer);
        Finish(missing);
        var r = Report().Skills.Single(s => s.Skill == "READING");
        Assert.Equal(3, r.Started);
        Assert.Equal(1, r.Abandoned);
        Assert.Equal(0, r.Passed);
        Assert.Equal(2, r.Attempts);
        Assert.Null(r.AverageResponseMs);
        Assert.Null(r.Index);
        Assert.Contains("time", r.Insufficient);
    }

    [Fact]
    public void Speaking_uses_turn_time_and_word_verdicts_once_and_isolates_evaluator_outages()
    {
        var e = Open(skill: SkillType.Speaking);
        Emit(e, SkillAttemptSubmitted, 1, null, 10000);
        Emit(e, SkillAttemptSubmitted, 1, null, 30000);
        Emit(e, SpeakingWordEvaluated, 1, "pass", props: Answer);
        Finish(e);
        var fallback = Open(skill: SkillType.Speaking);
        for (var i = 0; i < 3; i++) Emit(fallback, SkillEvaluationFailed, 1, props: Answer);
        Emit(fallback, SpeakingWordEvaluated, 1, "fail", props: """{"evaluationFailed":true,"evaluationVersion":"v1"}""");
        Finish(fallback, false);
        var r = Assert.Single(Report(scope: new(Skill: "SPEAKING")).Exercises);
        Assert.Equal(1, r.Attempts);
        Assert.Equal(2, r.Timed);
        Assert.Equal(20000d, r.AverageResponseMs);
        Assert.Equal(1d, r.OverallAccuracy);
        Assert.Equal(3, r.EvaluationErrors);
        Assert.Equal(1, r.ErrorActivities);
        Assert.Contains("evaluation", r.Flags);
    }

    [Fact]
    public void Segments_use_the_level_at_open_and_version_at_answer_and_preserve_unknowns()
    {
        var e = Open();
        Emit(e, SkillAttemptSubmitted, 1, "fail", 10000, Answer, "3.0");
        Emit(e, SkillAttemptSubmitted, 2, "pass", 20000, null, null);
        Emit(Open(hours: 240), SkillAttemptSubmitted, 1, "pass", 9000, Answer, "3.0");
        var f = new IntelFilter(Days: 2, Version: "3.0", Level: "B1", Skill: "READING", Cohort: "2026-11-11");
        var selection = new DifficultyFilter("TARGET_WORD", "t1", "v1");
        var r = Assert.Single(Report(scope: f, filter: selection).Exercises);
        Assert.Equal(1, r.Attempts);
        Assert.Equal(0d, r.OverallAccuracy);
        Assert.Empty(Report(scope: f with { Level = "A2" }).Exercises);
        Assert.Empty(Report(scope: f with { Cohort = "2026-12-01" }).Exercises);
        Assert.Empty(Report(scope: f, filter: selection with { Template = "t2" }).Exercises);
        Assert.Empty(Report(scope: f, filter: selection with { ExerciseType = "OTHER" }).Exercises);
        Assert.Single(Report(filter: new(EvaluationVersion: "UNKNOWN", Version: "UNKNOWN")).Exercises);
    }

    [Fact]
    public void Threshold_is_reapplied_to_every_group_even_when_the_whole_skill_is_ranked()
    {
        void Add(int i) => Emit(Open(user: i % 5), SkillAttemptSubmitted, 1, "fail", 40000,
            i == 29 ? """{"exerciseTemplate":"t2"}""" : Answer);
        for (var i = 0; i < 29; i++) Add(i);
        var small = Report(new());
        Assert.Empty(small.Ranking);
        var few = Assert.Single(small.Exercises);
        Assert.Equal(29, few.Attempts);
        Assert.Null(few.Index);
        Assert.Empty(few.Flags);
        Add(29);
        var report = Report(new());
        Assert.Equal("READING", Assert.Single(report.Ranking));
        Assert.Equal(50d, report.Skills.Single(r => r.Skill == "READING").Index);
        Assert.All(report.Exercises, r => Assert.Null(r.Index));
        Assert.Empty(Report(new(), filter: new(Template: "t1")).Ranking);
        Assert.Empty(Report(new(), scope: new(UserId: _users[0].Id)).Ranking);
    }

    [Fact]
    public void A_technical_outage_is_visible_even_without_a_single_graded_answer()
    {
        var e = Open(skill: SkillType.Writing);
        for (var i = 0; i < 3; i++) Emit(e, SkillEvaluationFailed, 1, ms: 9000);
        var r = Assert.Single(Report(new()).Exercises);
        Assert.True(r.RepeatedEvaluationErrors);
        Assert.Equal(0, r.Attempts);
        Assert.Null(r.Index);
        Assert.Null(r.FailureRate);
        Assert.Null(r.AverageResponseMs);
        Assert.Empty(r.Flags);
    }

    [Fact]
    public void Configuration_is_validated_and_response_penalty_is_bounded()
    {
        Assert.True(new DifficultyOptions().Valid());
        Assert.False(new DifficultyOptions { FirstWeight = 95 }.Valid());
        Assert.False(new DifficultyOptions { MinimumLearners = 0 }.Valid());
        Assert.False(new DifficultyOptions { NormalMs = [] }.Valid());
        var e = Open();
        Emit(e, SkillAttemptSubmitted, 1, "fail", 300000, Answer);
        Emit(e, SkillAttemptSubmitted, 2, "fail", 300000, Answer);
        Emit(e, SessionAbandoned);
        Assert.Equal(100d, Assert.Single(Report().Exercises).Index);
        var custom = new DifficultyOptions
        {
            MinimumLearners = 1, MinimumActivities = 1, MinimumAttempts = 1,
            FirstWeight = 0, RetryWeight = 100, AbandonWeight = 0, TimeWeight = 0,
        };
        Assert.True(custom.Valid());
        Assert.Equal(100d, Assert.Single(Report(custom).Exercises).Index);
    }
}
