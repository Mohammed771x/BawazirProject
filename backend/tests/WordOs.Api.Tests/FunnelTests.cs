using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WordOs.Api.Admin;
using WordOs.Api.Tests.Qa;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Users;
using WordOs.Domain.Words;

namespace WordOs.Api.Tests;

/// <summary>
/// The learning funnel's arithmetic (ADR-144), over learners and words whose
/// every date the test chose — so every expected figure can be worked out by
/// hand.
/// </summary>
public class FunnelTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);
    private static readonly WordOsConfiguration Config = new();

    /// <summary>A world built by hand: learners, what they did and when.</summary>
    private sealed class World
    {
        public List<User> Users { get; } = [];
        public List<Word> Words { get; } = [];
        public List<AnalyticsEvent> Events { get; } = [];
        public List<ActivityEvent> Activity { get; } = [];

        public User Learner(double daysAgo, bool onboarded = true, string? platform = null, string? version = null)
        {
            var at = Now.AddDays(-daysAgo);
            var u = User.Register($"u{Users.Count}@test.dev", "hash", $"U{Users.Count}", Config, at, phoneCountryCode: "967", phoneNumber: "770000001");
            if (onboarded)
            {
                u.AdvanceOnboarding(OnboardingStage.Placement);
                u.AdvanceOnboarding(OnboardingStage.Complete);
            }
            Users.Add(u);
            if (platform is not null) Event(u, AnalyticsEventNames.AppOpen, at, AnalyticsSource.Client, platform: platform, version: version);
            return u;
        }

        public void Event(User u, string name, DateTimeOffset at, AnalyticsSource source = AnalyticsSource.Server, SkillType? skill = null,
            Guid? session = null, string? props = null, string? platform = null, string? version = null) =>
            Events.Add(AnalyticsEvent.Create(u.Id, name, source, at, at, sessionId: session, skill: skill, propsJson: props, platform: platform, appVersion: version));

        public Word Word(User u, DateTimeOffset at)
        {
            var w = Domain.Words.Word.Add(u.Id, $"s{Words.Count}", $"word{Words.Count}", "معنى", "a word", "n", CefrLevel.B1, Config, at);
            Words.Add(w);
            return w;
        }

        /// <summary>An exercise on one word: opened, and — unless it was only opened — judged.</summary>
        public void Practise(User u, Word w, DateTimeOffset at, bool? passed, double minutes = 10)
        {
            var skill = w.CurrentSkill!.Value;
            var session = Guid.NewGuid();
            Event(u, AnalyticsEventNames.PracticeStarted, at, skill: skill, session: session, props: """{"practice":false}""");
            w.RecordSkillStarted(skill, at);
            if (passed is not { } p) return;
            Event(u, AnalyticsEventNames.LearningSessionStarted, at, skill: skill, session: session, props: """{"kind":"skill","practice":false}""");
            w.ApplySessionResult(skill, p, Config, at.AddMinutes(minutes));
        }

        public IntelFunnel Funnel(int? window = null, IntelFilter? filter = null) =>
            new(new IntelScope(Data(), filter ?? new IntelFilter(Days: 365)), window);

        public IntelDataset Data() => new()
        {
            Now = Now, Config = Config, Options = new AdminIntelOptions(), Learners = Users, Words = Words, Sessions = [], Reviews = [],
            LevelChanges = [], Activity = Activity, Events = Events, Feedback = [],
        };
    }

    private static int[] Counts(FunnelResult r) => r.Stages.Select(s => s.Count).ToArray();

    private static int Of(IReadOnlyList<StopReason> reasons, string key) => reasons.Where(r => r.Key == key).Sum(r => r.Count);

    // ── The student funnel ───────────────────────────────────────────────────

    [Fact]
    public void The_briefs_own_example_comes_out_as_written()
    {
        var world = new World();
        for (var i = 0; i < 100; i++)
        {
            var u = world.Learner(daysAgo: 60);
            var t = u.CreatedAt;
            if (i >= 80) continue;
            // Each adds two words: the second must not count them twice.
            var w = world.Word(u, t.AddHours(1));
            world.Word(u, t.AddHours(2));
            if (i >= 60) continue;
            world.Practise(u, w, t.AddHours(4), passed: i < 45 ? true : null);
            if (i >= 25) continue;
            for (var skill = 1; skill < (i < 12 ? 5 : 2); skill++) world.Practise(u, w, t.AddDays(2 * skill).AddHours(6), true);
        }

        var r = world.Funnel().Students();

        Assert.Equal([100, 80, 60, 45, 25, 12], Counts(r));
        Assert.Equal([0.8, 0.75, 0.75, 0.5556, 0.48], r.Stages.Skip(1).Select(s => Math.Round(s.Conversion!.Value, 4)));
        Assert.Equal([0.2, 0.25, 0.25, 0.4444, 0.52], r.Stages.Skip(1).Select(s => Math.Round(s.DropOff!.Value, 4)));
        Assert.Equal(0.12, r.Stages[^1].Share!.Value, 4);
        // Nobody has been seen for weeks, so all who are missing are lost. The
        // first three steps lose 20, 20 and 15; the largest share goes last.
        Assert.Equal([20, 20, 15, 20, 13], r.Stages.Skip(1).Select(s => s.Lost));
        Assert.Equal(20, r.MostLost!.Lost);
        Assert.Equal(Funnel.FirstActive, r.Steepest!.To);

        var word = r.Stages[1];
        Assert.Equal(TimeSpan.FromHours(1).TotalMilliseconds, word.AvgFromPreviousMs!.Value, 1);
        Assert.Equal(80, word.TimeSample);
        Assert.Equal(TimeSpan.FromHours(3).TotalMilliseconds, r.Stages[2].AvgFromPreviousMs!.Value, 1);
        Assert.Equal(TimeSpan.FromHours(4).TotalMilliseconds, r.Stages[2].AvgFromStartMs!.Value, 1);
    }

    [Fact]
    public void A_second_word_past_reading_is_not_a_second_skill()
    {
        var world = new World();
        var u = world.Learner(30);
        foreach (var h in new[] { 1, 2, 3 }) world.Practise(u, world.Word(u, u.CreatedAt.AddHours(h)), u.CreatedAt.AddHours(h + 5), true);
        Assert.Equal([1, 1, 1, 1, 0, 0], Counts(world.Funnel().Students()));
    }

    [Fact]
    public void Free_practice_and_a_missing_record_neither_add_nor_remove_anyone()
    {
        var world = new World();
        var free = world.Learner(30);
        world.Word(free, free.CreatedAt.AddHours(1));
        world.Event(free, AnalyticsEventNames.PracticeStarted, free.CreatedAt.AddHours(2), skill: SkillType.Reading, session: Guid.NewGuid(), props: """{"practice":true}""");

        // Passed a skill, with no trace of the exercise: the pass is the proof.
        var old = world.Learner(30);
        world.Word(old, old.CreatedAt.AddHours(1)).ApplySessionResult(SkillType.Reading, true, Config, old.CreatedAt.AddHours(3));

        Assert.Equal([2, 2, 1, 1, 0, 0], Counts(world.Funnel().Students()));
    }

    [Fact]
    public void Everyone_missing_is_explained_and_only_those_gone_are_lost()
    {
        var world = new World();
        world.Learner(20, onboarded: false);
        world.Learner(20);
        world.Learner(0.5);                                                   // today: still coming
        var deleted = world.Learner(20);
        world.Word(deleted, deleted.CreatedAt.AddHours(1)).Delete(deleted.CreatedAt.AddHours(2));
        var idle = world.Learner(20);
        world.Word(idle, idle.CreatedAt.AddHours(1));
        var looked = world.Learner(20);
        world.Practise(looked, world.Word(looked, looked.CreatedAt.AddHours(1)), looked.CreatedAt.AddHours(2), null);
        var failed = world.Learner(20);
        world.Practise(failed, world.Word(failed, failed.CreatedAt.AddHours(1)), failed.CreatedAt.AddHours(2), false);

        var r = world.Funnel().Students();
        Assert.Equal([7, 4, 2, 0, 0, 0], Counts(r));
        var word = r.Stages[1].Reasons;
        Assert.Equal((1, 1, 1), (Of(word, "onboarding_incomplete"), Of(word, "no_word"), Of(word, "still_active")));
        Assert.Equal((3, 2), (r.Stages[1].Missing, r.Stages[1].Lost));
        Assert.Equal((1, 1), (Of(r.Stages[2].Reasons, "words_deleted"), Of(r.Stages[2].Reasons, "not_opened")));
        Assert.Equal((1, 1), (Of(r.Stages[3].Reasons, "unanswered"), Of(r.Stages[3].Reasons, "failed")));
        foreach (var s in r.Stages) Assert.Equal(s.Missing, s.Reasons.Sum(x => x.Count));
        Assert.Equal(["onboarding_incomplete", "no_word"], world.Funnel().StoppedStudents(Funnel.FirstWord)!
            .Where(x => x.Why.Lost).Select(x => x.Why.Key).OrderDescending());
    }

    // ── The measurement window ───────────────────────────────────────────────

    [Fact]
    public void A_window_gives_everyone_the_same_time_or_leaves_them_out()
    {
        var world = new World();
        var quick = world.Learner(40);
        world.Word(quick, quick.CreatedAt.AddDays(1));
        var slow = world.Learner(40);
        world.Word(slow, slow.CreatedAt.AddDays(10));
        world.Learner(3);

        Assert.Equal([3, 2, 0, 0, 0, 0], Counts(world.Funnel().Students()));

        var week = world.Funnel(window: 7).Students();
        Assert.Equal([2, 1, 0, 0, 0, 0], Counts(week));
        Assert.Equal(1, week.TooRecent);
        // They did add a word — later. Not lost, and said so.
        Assert.Equal(1, Of(week.Stages[1].Reasons, "late"));
        Assert.Equal(0, week.Stages[1].Lost);
        Assert.Equal(8, world.Funnel().MinimumDaysToActive);
    }

    // ── The word funnel ──────────────────────────────────────────────────────

    [Fact]
    public void Words_stop_because_the_learner_did_or_because_the_word_did()
    {
        var world = new World();

        // Gone for a month, with a word at Listening.
        var gone = world.Learner(40);
        world.Practise(gone, world.Word(gone, gone.CreatedAt.AddHours(1)), gone.CreatedAt.AddHours(2), true);

        // Here every day, with words in every other kind of trouble.
        var here = world.Learner(40);
        var t = here.CreatedAt;
        var done = world.Word(here, t.AddHours(1));
        for (var skill = 0; skill < 5; skill++) world.Practise(here, done, t.AddDays(3 * skill).AddHours(2), true);
        var stuck = world.Word(here, t.AddDays(1));
        world.Practise(here, stuck, t.AddDays(2), true);
        foreach (var d in new[] { 5, 8, 11 }) world.Practise(here, stuck, t.AddDays(d), false);
        world.Word(here, t.AddDays(3));                                        // due for weeks, never opened
        world.Word(here, t.AddDays(4)).Delete(t.AddDays(5));
        var waiting = world.Word(here, Now.AddDays(-1));
        world.Practise(here, waiting, Now.AddHours(-3), true);

        var funnel = world.Funnel();
        var r = funnel.Words();
        Assert.Equal([6, 6, 4, 4, 1, 1, 1], Counts(r));

        var loss = funnel.WordLoss();
        Assert.Equal((1, 1, 1, 1, 1), (Of(loss, "learner_stopped"), Of(loss, "struggling"), Of(loss, "not_practised"), Of(loss, "deleted"), Of(loss, "waiting")));
        Assert.Equal(4, loss.Where(x => x.Lost).Sum(x => x.Count));
        // Two lost before any practice, two after Reading; waiting is no loss.
        Assert.Equal((2, 2), (r.Stages[2].Lost, r.Stages[4].Lost));
        Assert.Equal(3, r.Stages[4].Missing);
        Assert.Equal("second_passed", r.Steepest!.To);

        // The learners' funnel tells the other half: one stopped, one finished.
        Assert.Equal([2, 2, 2, 2, 1, 1], Counts(funnel.Students()));

        var skills = funnel.BySkill();
        Assert.Equal([6, 4, 1, 1, 1], skills.Select(s => s.Arrived));
        Assert.Equal([4, 2, 1, 1, 1], skills.Select(s => s.Started));
        Assert.Equal([4, 1, 1, 1, 1], skills.Select(s => s.Passed));
        Assert.Equal("LISTENING", skills[1].Skill);
        Assert.Equal((1, 1, 1), (Of(skills[1].Reasons, "struggling"), Of(skills[1].Reasons, "learner_stopped"), Of(skills[1].Reasons, "waiting")));

        Assert.Equal(["deleted", "not_practised"], funnel.StoppedWords("first_started")!.Select(x => x.Why.Key).Order());
        Assert.Null(funnel.StoppedWords("nonsense"));
    }

    [Fact]
    public void A_skill_filter_follows_the_path_through_that_skill()
    {
        var world = new World();
        var u = world.Learner(40);
        var w = world.Word(u, u.CreatedAt.AddHours(1));
        world.Practise(u, w, u.CreatedAt.AddHours(2), true);
        world.Practise(u, w, u.CreatedAt.AddDays(3), false);
        var v = world.Learner(40);
        world.Word(v, v.CreatedAt.AddHours(1));

        var f = world.Funnel(filter: new IntelFilter(Days: 365, Skill: "LISTENING"));
        // Registered, added, arrived at Listening, opened it, passed it, Active.
        Assert.Equal([2, 2, 1, 1, 0, 0], Counts(f.Students()));
        Assert.Equal([2, 2, 1, 1, 0, 0], Counts(f.Words()));
        Assert.Equal(1, Of(f.Students().Stages[2].Reasons, "not_arrived"));
        Assert.Equal(1, Of(f.Students().Stages[4].Reasons, "failed"));
    }

    // ── Times ────────────────────────────────────────────────────────────────

    [Fact]
    public void Times_are_measured_between_the_right_moments_and_skip_a_moved_clock()
    {
        var world = new World();
        void Run(double gapDays, bool moved)
        {
            var u = world.Learner(60);
            var w = world.Word(u, u.CreatedAt.AddHours(2));
            for (var s = 0; s < 5; s++) world.Practise(u, w, u.CreatedAt.AddHours(5).AddDays(gapDays * s), true, minutes: 30);
            if (moved) world.Activity.Add(ActivityEvent.Record(u.Id, ActivityType.ScheduleAdvanced, u.CreatedAt.AddDays(1)));
        }
        Run(2, moved: false);
        Run(4, moved: false);
        Run(0.01, moved: true);

        var times = world.Funnel().Times().ToDictionary(t => t.Key);
        double Hours(string key) => times[key].AvgMs!.Value / 3_600_000;
        Assert.Equal(2, times["registration_to_word"].Sample);
        Assert.Equal(2, Hours("registration_to_word"), 3);
        Assert.Equal(3, Hours("word_to_practice"), 3);
        Assert.Equal(0.5, Hours("practice_to_pass"), 3);
        Assert.Equal(8, times["between_skills"].Sample);
        Assert.Equal(72, Hours("between_skills"), 3);
        Assert.Equal(72, Hours("between_reading_listening"), 3);
        // 3 h to practice, four gaps of 2 or 4 days, 30 minutes to pass.
        Assert.Equal(3.5 + 12 * 24, Hours("word_to_active"), 3);
        // The moved learner is in the funnel, only not in its times.
        Assert.Equal(3, world.Funnel().Students().Stages[^1].Count);
        Assert.Equal(2, world.Funnel().Students().Stages[^1].TimeSample);
    }

    // ── Cohorts ──────────────────────────────────────────────────────────────

    [Fact]
    public void Cohorts_are_whole_weeks_measured_alike()
    {
        var world = new World();
        // Saturday 7 November 2026 and the Friday that ends its week.
        foreach (var day in new[] { 7, 13 })
        {
            var at = new DateTimeOffset(2026, 11, day, 9, 0, 0, TimeSpan.Zero);
            var u = world.Learner((Now - at).TotalDays);
            var w = world.Word(u, at.AddHours(1));
            world.Practise(u, w, at.AddHours(2), true);
            // One learns again on day 2, inside D1's window; the other on day 5, in none.
            world.Practise(u, w, at.AddDays(day == 7 ? 2 : 5), true);
        }
        world.Learner(3); // this week: nothing can be said of D7 yet

        var cohorts = world.Funnel(filter: new IntelFilter(Days: 40)).Cohorts(daily: false);
        var november = cohorts.Single(c => c.Cohort == "2026-11-07");
        Assert.Equal((2, "2026-11-13", false), (november.Size, november.Until, november.Open));
        Assert.Equal((2, 0), (november.FirstSkill.Count, november.FirstActive.Count));
        Assert.Equal((1, 2), (november.D1.Count, november.D1.Of));
        Assert.Equal((0, 2), (november.D7.Count, november.D7.Of));
        Assert.Equal(2, november.D30.Of);

        var recent = cohorts[0];
        Assert.True(recent.Open);
        Assert.Null(recent.D7.Rate);
        Assert.Equal(0, recent.D7.Of);

        // The same week chosen as a filter replaces the date range.
        var chosen = world.Funnel(filter: new IntelFilter(Days: 1, Cohort: "2026-11-10"));
        Assert.Equal(2, chosen.Students().Population);
        Assert.Equal(2, chosen.Words().Population);
        Assert.Equal(2, world.Funnel(filter: new IntelFilter(Days: 60)).Cohorts(daily: true).Count(c => c.Cohort.StartsWith("2026-11")));
    }

    [Fact]
    public void Learners_are_filed_under_the_phone_they_started_on()
    {
        var world = new World();
        var android = world.Learner(30, platform: "android", version: "dev");
        world.Event(android, AnalyticsEventNames.AppOpen, Now.AddDays(-2), AnalyticsSource.Client, platform: "android", version: "1.4.0");
        world.Word(android, android.CreatedAt.AddHours(1));
        world.Learner(30, platform: "iOS", version: "1.4.0");
        world.Learner(30);

        var by = world.Funnel().Breakdowns().ToDictionary(b => b.Key);
        Assert.Equal(["android", "ios", "unknown"], by["platform"].Rows.Select(r => r.Value).Order());
        Assert.Equal(1, by["version"].Rows.Single(r => r.Value == "1.4.0").Size);
        Assert.Equal([1, 1, 0, 0, 0, 0], by["version"].Rows.Single(r => r.Value == "dev").Counts);
        foreach (var b in by.Values) Assert.Equal(3, b.Rows.Sum(r => r.Size));

        Assert.Equal(1, world.Funnel(filter: new IntelFilter(Days: 365, Platform: "IOS")).Students().Population);
        Assert.Equal(1, world.Funnel(filter: new IntelFilter(Days: 365, Version: "dev")).Students().Population);
    }

    /// <summary>WordOS AI reads the same funnel, whole, and no one's identity.</summary>
    [Fact]
    public async Task The_assistant_is_given_the_same_figures_in_full()
    {
        var world = new World();
        for (var i = 0; i < 120; i++)
        {
            var u = world.Learner(2 + i, onboarded: i % 5 != 0, platform: i % 2 == 0 ? "android" : "ios", version: "dev");
            if (i % 3 == 0) continue;
            var w = world.Word(u, u.CreatedAt.AddHours(1));
            if (i % 4 != 0) world.Practise(u, w, u.CreatedAt.AddHours(3), i % 7 == 0 ? null : i % 5 != 1);
        }

        var result = await AgentTools.RunAsync("funnel", """{"days":365}""", world.Data(), null!, new Privacy(false), "t", default);
        Assert.Null(result.Error);
        var json = JsonDocument.Parse(result.ModelJson).RootElement; // whole: truncated JSON does not parse
        Assert.Equal(Counts(world.Funnel().Students()), json.GetProperty("students").GetProperty("stages").EnumerateArray().Select(s => s.GetProperty("count").GetInt32()));
        Assert.Equal(2, result.Attachments.Count);
        Assert.DoesNotContain("@test.dev", result.ModelJson);
    }

    [Fact]
    public void An_empty_period_is_empty_and_not_an_error()
    {
        var f = new World().Funnel();
        Assert.All(f.Students().Stages, s => Assert.Null(s.Share));
        Assert.Null(f.Words().MostLost);
        Assert.Empty(f.Cohorts(false));
        Assert.All(f.Times(), t => Assert.Null(t.AvgMs));
    }
}

/// <summary>The same funnel through the API, from rows the API itself wrote.</summary>
[Collection(PostgresCollection.Name)]
public class FunnelApiTests(PostgresFixture db) : QaApiBase(db)
{
    [SkippableFact]
    public async Task The_page_the_overview_and_the_lists_agree()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var a = await RegisterAsync();
        await AddWordAsync(a, "meadow", "مرج");
        (await a.Client.PostAsync("/api/sessions/reading/start", null)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Forbidden, (await a.Client.GetAsync("/api/admin/intel/funnel")).StatusCode);

        var owner = (await RegisterWithRoleAsync("Owner")).Client;
        var page = await owner.GetFromJsonAsync<JsonElement>($"/api/admin/intel/funnel?days=1&userId={a.Id}&cohortBy=day");
        int[] Students(JsonElement r) => r.GetProperty("students").GetProperty("stages").EnumerateArray().Select(s => s.GetProperty("count").GetInt32()).ToArray();
        Assert.Equal([1, 1, 1, 0, 0, 0], Students(page));
        Assert.Equal([1, 1, 1, 0, 0, 0, 0], page.GetProperty("words").GetProperty("stages").EnumerateArray().Select(s => s.GetProperty("count").GetInt32()));
        Assert.Equal(1, page.GetProperty("cohorts").GetArrayLength());

        var overview = await owner.GetFromJsonAsync<JsonElement>($"/api/admin/intel/overview?days=1&userId={a.Id}");
        Assert.Equal(Students(page), overview.GetProperty("funnel").EnumerateArray().Select(s => s.GetProperty("count").GetInt32()));

        var stopped = await owner.GetFromJsonAsync<JsonElement>($"/api/admin/intel/funnel/stopped?stage=first_skill_passed&days=1&userId={a.Id}");
        Assert.Equal(a.Id, stopped.GetProperty("rows")[0].GetProperty("id").GetGuid());
        var words = await owner.GetFromJsonAsync<JsonElement>($"/api/admin/intel/funnel/stopped?kind=word&stage=first_passed&days=1&userId={a.Id}");
        Assert.Equal("meadow", words.GetProperty("words")[0].GetProperty("text").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync("/api/admin/intel/funnel/stopped?stage=nope")).StatusCode);
    }
}
