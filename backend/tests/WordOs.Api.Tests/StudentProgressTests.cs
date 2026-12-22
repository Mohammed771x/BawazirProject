using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WordOs.Api.Admin;
using WordOs.Api.Tests.Qa;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;

namespace WordOs.Api.Tests;

/// <summary>
/// The learner's own progress, end to end (ADR-148): real lessons played over
/// the real API, and figures worked out by hand from what was played.
/// </summary>
[Collection(PostgresCollection.Name)]
public class StudentProgressTests(PostgresFixture db) : QaApiBase(db)
{
    // ── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>Forward to this weekday, mid-morning in Riyadh.</summary>
    private void GoTo(DayOfWeek day)
    {
        var offset = TimeSpan.FromHours(3);
        var now = Clock.GetUtcNow().ToOffset(offset);
        var at = new DateTimeOffset(now.Date.AddHours(10), offset);
        while (at <= now || at.DayOfWeek != day) at = at.AddDays(1);
        Clock.Advance(at - now);
    }

    private async Task<List<Guid>> AddWordsAsync(Learner l, int count)
    {
        var ids = new List<Guid>();
        for (var i = 0; i < count; i++)
        {
            ids.Add(await AddWordAsync(l, $"w{Guid.NewGuid():N}"[..9], $"معنى {Guid.NewGuid():N}"[..14]));
            Clock.Advance(TimeSpan.FromSeconds(1));
        }
        return ids;
    }

    private static async Task<JsonElement> ProgressAsync(Learner l)
    {
        var response = await l.Client.GetAsync("/api/progress");
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await JsonAsync(response);
    }

    private static int Int(JsonElement e, string name) => e.GetProperty(name).GetInt32();
    private static double? Num(JsonElement e, string name) =>
        e.GetProperty(name) is { ValueKind: not JsonValueKind.Null } v ? v.GetDouble() : null;

    private static JsonElement Skill(JsonElement page, string skill) =>
        page.GetProperty("skills").EnumerateArray().Single(s => s.GetProperty("skill").GetString() == skill);

    private static JsonElement Metric(JsonElement page, string metric) =>
        page.GetProperty("comparison").EnumerateArray().Single(s => s.GetProperty("metric").GetString() == metric);

    /// <summary>Starts an exercise, answers it and finishes it. Every skill but Speaking.</summary>
    private async Task PlayAsync(Learner l, string skill, bool right, bool finish = true, int? only = null, TimeSpan? taking = null,
        bool practice = false)
    {
        var session = await JsonAsync(await l.Client.PostAsync($"/api/sessions/{skill}/start{(practice ? "?practice=true" : "")}", null));
        var id = session.GetProperty("id").GetGuid();
        Dictionary<Guid, string> key;
        await using (var c = Db.CreateContext())
            key = await c.SessionItems.Where(i => i.SessionId == id).ToDictionaryAsync(i => i.Id, i => i.CorrectAnswer);

        Guid? next = session.GetProperty("progress").GetProperty("nextItemId").GetGuid();
        for (var given = 0; next is { } item && given < (only ?? 200); given++)
        {
            var writing = skill == "writing";
            var reply = await l.Client.PostAsJsonAsync($"/api/sessions/{id}/{(writing ? "writing" : "answer")}", new
            {
                itemId = item,
                answer = writing ? $"Yesterday I saw {(right ? key[item] : "nothing")} near my house." : right ? key[item] : "definitely not this",
            });
            Assert.True(reply.IsSuccessStatusCode, await reply.Content.ReadAsStringAsync());
            var after = (await JsonAsync(reply)).GetProperty("progress").GetProperty("nextItemId");
            next = after.ValueKind == JsonValueKind.Null ? null : after.GetGuid();
        }
        if (taking is { } t) Clock.Advance(t);
        if (finish) (await l.Client.PostAsync($"/api/sessions/{id}/complete", null)).EnsureSuccessStatusCode();
    }

    /// <summary>Says each word once and ends the conversation.</summary>
    private async Task SpeakAsync(Learner l)
    {
        var session = await JsonAsync(await l.Client.PostAsync("/api/sessions/speaking/start", null));
        var id = session.GetProperty("id").GetGuid();
        var words = session.GetProperty("targetWords").EnumerateArray().Select(w => w.GetProperty("text").GetString());
        var said = await l.Client.PostAsJsonAsync($"/api/sessions/{id}/speaking/turn",
            new { transcript = $"I really like {string.Join(" and ", words)} every day." });
        Assert.True(said.IsSuccessStatusCode, await said.Content.ReadAsStringAsync());
        (await l.Client.PostAsync($"/api/sessions/{id}/complete", null)).EnsureSuccessStatusCode();
    }

    // ── A new learner ────────────────────────────────────────────────────────

    [SkippableFact]
    public async Task A_new_learner_sees_zeros_for_counts_and_nothing_for_rates()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        var page = await ProgressAsync(l);

        foreach (var name in new[] { "added", "inProgress", "active", "archived", "awaitingPractice" })
            Assert.Equal(0, Int(page.GetProperty("vocabulary"), name));
        Assert.Equal(["READING", "LISTENING", "SPEAKING", "SPELLING", "WRITING"],
            page.GetProperty("skills").EnumerateArray().Select(s => s.GetProperty("skill").GetString()));
        Assert.All(page.GetProperty("skills").EnumerateArray(), s =>
        {
            Assert.Equal(0, Int(s, "eligible"));
            foreach (var rate in new[] { "firstAttemptAccuracy", "overallAccuracy", "successRate", "retryRate" }) Assert.Null(Num(s, rate));
        });
        var c = page.GetProperty("consistency");
        Assert.Equal((0, 0, 0, 4), (Int(c, "currentStreak"), Int(c, "longestStreak"), Int(c, "learningDaysThisWeek"), Int(c, "goalDays")));
        Assert.False(c.GetProperty("goalMet").GetBoolean());
        Assert.All(page.GetProperty("comparison").EnumerateArray(), x => Assert.Equal("NOT_ENOUGH", x.GetProperty("verdict").GetString()));
        Assert.All(page.GetProperty("badges").EnumerateArray(), b => Assert.Null(Num(b, "earned")));
        Assert.Single(page.GetProperty("trends").GetProperty("weeks").EnumerateArray());
        Assert.False(page.GetProperty("trends").GetProperty("countsReady").GetBoolean());
    }

    [SkippableFact]
    public async Task Nobody_reads_it_without_signing_in()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        Assert.Equal(HttpStatusCode.Unauthorized, (await NewClient().GetAsync("/api/progress")).StatusCode);
    }

    // ── Words and skills ─────────────────────────────────────────────────────

    [SkippableFact]
    public async Task Each_skill_counts_only_the_words_whose_turn_has_come_and_agrees_with_the_hub()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Sunday);
        await AddWordsAsync(l, 3);
        await PlayAsync(l, "reading", right: true);
        await AddWordsAsync(l, 2);

        var page = await ProgressAsync(l);
        var reading = Skill(page, "READING");
        Assert.Equal((5, 3, 2, 2, 0, 0), (Int(reading, "eligible"), Int(reading, "completed"), Int(reading, "pending"),
            Int(reading, "readyNow"), Int(reading, "opensLater"), Int(reading, "notReached")));
        // Three words are at Listening, and it opens in two days: waiting, not due.
        var listening = Skill(page, "LISTENING");
        Assert.Equal((3, 0, 3, 0, 3, 2), (Int(listening, "eligible"), Int(listening, "completed"), Int(listening, "pending"),
            Int(listening, "readyNow"), Int(listening, "opensLater"), Int(listening, "notReached")));
        Assert.Equal(0, Int(Skill(page, "SPEAKING"), "eligible"));
        Assert.Equal(2, Int(page.GetProperty("vocabulary"), "awaitingPractice"));
        Assert.Equal((5, 5, 0), (Int(page.GetProperty("vocabulary"), "added"), Int(page.GetProperty("vocabulary"), "inProgress"),
            Int(page.GetProperty("vocabulary"), "active")));

        // Nothing is done and two days pass: the figures move on their own.
        Clock.SkipDays(2);
        page = await ProgressAsync(l);
        Assert.Equal((3, 0), (Int(Skill(page, "LISTENING"), "readyNow"), Int(Skill(page, "LISTENING"), "opensLater")));
        Assert.Equal(5, Int(page.GetProperty("vocabulary"), "awaitingPractice"));

        var hub = await l.Client.GetFromJsonAsync<JsonElement>("/api/hub");
        foreach (var card in hub.GetProperty("skills").EnumerateArray())
            Assert.Equal(Int(card, "dueWordCount"), Int(Skill(page, card.GetProperty("skill").GetString()!), "readyNow"));
        Assert.Equal(Int(hub.GetProperty("vocabulary"), "learning"), Int(page.GetProperty("vocabulary"), "inProgress"));

        // One stage of the journey opens as a list of its own words.
        var stage = await l.Client.GetFromJsonAsync<JsonElement>("/api/words?skill=LISTENING");
        Assert.Equal(3, Int(stage, "total"));
        Assert.Equal(HttpStatusCode.BadRequest, (await l.Client.GetAsync("/api/words?skill=JUGGLING")).StatusCode);
    }

    [SkippableFact]
    public async Task Five_skills_take_a_word_to_active_and_the_admin_area_says_the_same()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Saturday);
        await AddWordsAsync(l, 2);

        await PlayAsync(l, "reading", right: false, taking: TimeSpan.FromMinutes(4)); // missed, and tried again after the gap
        Clock.SkipDays(2);
        await PlayAsync(l, "reading", right: true, taking: TimeSpan.FromMinutes(3));
        Clock.SkipDays(2);
        await PlayAsync(l, "listening", right: true);
        Clock.SkipDays(2);
        await SpeakAsync(l);
        Clock.SkipDays(2);
        await PlayAsync(l, "spelling", right: true);
        Clock.SkipDays(2);
        await PlayAsync(l, "writing", right: false); // three tries at each, none of them right
        Clock.SkipDays(2);
        await PlayAsync(l, "writing", right: true);
        // Left half-way: its answers count, and it finished nothing.
        await AddWordsAsync(l, 1);
        await PlayAsync(l, "reading", right: false, finish: false, only: 2);

        var page = await ProgressAsync(l);
        var words = page.GetProperty("vocabulary");
        Assert.Equal((3, 1, 2), (Int(words, "added"), Int(words, "inProgress"), Int(words, "active")));
        var reading = Skill(page, "READING");
        Assert.Equal(0.5, Num(reading, "successRate"));
        Assert.Equal((3, 2), (Int(reading, "eligible"), Int(reading, "completed")));
        // Two decided wrong, then two right.
        Assert.Equal((0.5, 1), (Num(Skill(page, "WRITING"), "successRate"), Num(Skill(page, "SPELLING"), "overallAccuracy")));
        Assert.Equal(0.25, Num(Skill(page, "WRITING"), "overallAccuracy")); // 2 right of 6 + 2 answers

        // A conversation is judged as a whole: no questions, so no accuracy.
        var speaking = Skill(page, "SPEAKING");
        Assert.Equal((0, 2), (Int(speaking, "questions"), Int(speaking, "wordsJudged")));
        Assert.Null(Num(speaking, "firstAttemptAccuracy"));
        Assert.Equal(1, Num(speaking, "successRate"));
        // Two spellings, both right, are two answers and not yet "100%".
        Assert.False(Skill(page, "SPELLING").GetProperty("accuracyReady").GetBoolean());
        Assert.True(reading.GetProperty("accuracyReady").GetBoolean());
        Assert.True(reading.GetProperty("successReady").GetBoolean());

        Assert.Equal(7, Int(page.GetProperty("totals"), "sessions"));
        Assert.Equal(7, Int(page.GetProperty("totals"), "learningDays"));
        Assert.Equal([2, 0, 0, 0, 0, 0, 0, 2],
            page.GetProperty("journey").EnumerateArray().Select((s, i) => i is 0 or 7 ? Int(s, "passed") - (i == 0 ? 1 : 0) : 0));
        var all = page.GetProperty("badges").EnumerateArray().Single(b => b.GetProperty("key").GetString() == "ALL_SKILLS");
        Assert.Equal(5, Int(all, "earned"));

        // ── The admin area, asked about this learner over all time ───────────
        await using var context = Db.CreateContext();
        var data = await IntelDataset.LoadAsync(context, new WordOsConfiguration(), new AdminIntelOptions(), Clock.GetUtcNow(), default);
        var scope = new IntelScope(data, new IntelFilter(UserId: l.Id, Days: 3650));
        foreach (var skill in IntelMetrics.Skills)
        {
            var theirs = IntelMetrics.SkillSummaryFor(scope, skill);
            var mine = Skill(page, skill.ToWire());
            Assert.Equal(theirs.Questions, Int(mine, "questions"));
            Assert.Equal(theirs.Attempts, Int(mine, "answers"));
            Assert.Equal(theirs.Passed + theirs.Failed, Int(mine, "wordsJudged"));
            void Same(double? admin, string name) => Assert.Equal(admin is { } v ? Math.Round(v, 4) : null, Num(mine, name));
            Same(theirs.FirstAttemptAccuracy, "firstAttemptAccuracy");
            Same(theirs.OverallAccuracy, "overallAccuracy");
            Same(theirs.PassRate, "successRate");
            Same(theirs.RetryRate, "retryRate");
        }
        // The dictionary's own measures, over a dataset with nobody else in it.
        var alone = new IntelDataset
        {
            Now = data.Now, Config = data.Config, Options = data.Options, Learners = [data.LearnerById(l.Id)!], Words = data.Words,
            Sessions = data.Sessions, Reviews = data.Reviews, LevelChanges = data.LevelChanges, Activity = data.Activity,
            Events = data.Events, Feedback = data.Feedback, Films = data.Films,
        };
        var today = data.Day(data.Now);
        double Measure(string key) => IntelMeasures.Measure(alone, key, today.AddDays(-400), today, null).Value!.Value;
        Assert.Equal(Measure("learning_days"), Int(page.GetProperty("totals"), "learningDays"));
        Assert.Equal(Measure("learning_minutes"), Num(page.GetProperty("totals"), "learningMinutes"));
        Assert.True(Measure("learning_minutes") >= 7);
        Assert.Equal(Measure("words_added"), Int(words, "added"));
        Assert.Equal(Measure("words_entered_active"), Int(words, "active"));
    }

    // ── Learning days, streak and goal ───────────────────────────────────────

    [SkippableFact]
    public async Task Opening_the_app_or_a_lesson_never_makes_a_learning_day()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Sunday);
        await AddWordsAsync(l, 2);
        (await l.Client.PostAsJsonAsync("/api/events", new
        {
            sessionId = "s1",
            events = new[] { new { name = "app_open", at = Clock.GetUtcNow(), eventId = Guid.NewGuid() } },
        })).EnsureSuccessStatusCode();
        await l.Client.GetAsync("/api/hub");
        await PlayAsync(l, "reading", right: true, finish: false, only: 1);

        var c = (await ProgressAsync(l)).GetProperty("consistency");
        Assert.Equal((0, 0), (Int(c, "currentStreak"), Int(c, "learningDaysThisWeek")));

        await PlayAsync(l, "reading", right: true); // resumed where it was left, and finished
        c = (await ProgressAsync(l)).GetProperty("consistency");
        Assert.Equal((1, 1), (Int(c, "currentStreak"), Int(c, "learningDaysThisWeek")));
        Assert.True(c.GetProperty("learnedToday").GetBoolean());
    }

    [SkippableFact]
    public async Task Practice_keeps_a_streak_alive_and_is_no_official_session()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Sunday);
        await AddWordsAsync(l, 2);
        await PlayAsync(l, "reading", right: true);
        GoTo(DayOfWeek.Monday); // the gap: nothing is due
        await PlayAsync(l, "reading", right: true, practice: true);

        var page = await ProgressAsync(l);
        Assert.Equal(2, Int(page.GetProperty("consistency"), "currentStreak"));
        var week = page.GetProperty("week");
        Assert.Equal((2, 1, 1, 2), (Int(week, "learningDays"), Int(week, "sessions"), Int(week, "practice"), Int(week, "skillsCompleted")));
        var days = week.GetProperty("days").EnumerateArray().ToList();
        Assert.Equal(7, days.Count);
        Assert.Equal([false, true, true, false, false, false, false], days.Select(d => d.GetProperty("learned").GetBoolean()));
        Assert.True(days[2].GetProperty("today").GetBoolean());
        Assert.Equal([false, false, false, true, true, true, true], days.Select(d => d.GetProperty("future").GetBoolean()));

        // A day later it still stands; two days later it is over, and remembered.
        GoTo(DayOfWeek.Tuesday);
        Assert.Equal(2, Int((await ProgressAsync(l)).GetProperty("consistency"), "currentStreak"));
        GoTo(DayOfWeek.Wednesday);
        var c = (await ProgressAsync(l)).GetProperty("consistency");
        Assert.Equal((0, 2), (Int(c, "currentStreak"), Int(c, "longestStreak")));
    }

    [SkippableFact]
    public async Task The_learner_sets_the_weekly_goal()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Sunday);
        await AddWordsAsync(l, 1);
        await PlayAsync(l, "reading", right: true);
        foreach (var bad in new[] { 0, 8 })
            Assert.Equal(HttpStatusCode.BadRequest, (await l.Client.PutAsJsonAsync("/api/progress/goal", new { days = bad })).StatusCode);
        Assert.False((await ProgressAsync(l)).GetProperty("consistency").GetProperty("goalChosen").GetBoolean());

        (await l.Client.PutAsJsonAsync("/api/progress/goal", new { days = 1 })).EnsureSuccessStatusCode();
        var c = (await ProgressAsync(l)).GetProperty("consistency");
        Assert.Equal(1, Int(c, "goalDays"));
        Assert.True(c.GetProperty("goalMet").GetBoolean());
        Assert.True(c.GetProperty("goalChosen").GetBoolean());
    }

    // ── Weeks ────────────────────────────────────────────────────────────────

    [SkippableFact]
    public async Task Two_weeks_are_compared_only_when_there_is_enough_to_compare()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Saturday);
        Clock.Advance(TimeSpan.FromMinutes(1));
        // Last week: six words read wrong on Saturday, and right on Monday.
        await AddWordsAsync(l, 6);
        await PlayAsync(l, "reading", right: false);
        GoTo(DayOfWeek.Monday);
        Clock.Advance(TimeSpan.FromHours(1));
        await PlayAsync(l, "reading", right: true);

        string? Verdict(JsonElement page, string metric) => Metric(page, metric).GetProperty("verdict").GetString();
        string? Why(JsonElement page, string metric) => Metric(page, metric).GetProperty("reason").GetString();

        // Joined this very week: there is no last week.
        Assert.Equal("NO_PREVIOUS_WEEK", Why(await ProgressAsync(l), "LEARNING_DAYS"));

        GoTo(DayOfWeek.Saturday);
        await PlayAsync(l, "listening", right: true);
        var young = await ProgressAsync(l);
        Assert.Equal("WEEK_JUST_STARTED", Why(young, "LEARNING_DAYS"));
        Assert.Null(Num(Metric(young, "LEARNING_DAYS"), "current"));

        // Whatever day this test runs on, they were here for all of last week.
        GoTo(DayOfWeek.Monday);
        Clock.Advance(TimeSpan.FromHours(3));
        await using (var c = Db.CreateContext())
            await c.Users.Where(u => u.Id == l.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.CreatedAt, x => x.CreatedAt.AddDays(-20)));

        var page = await ProgressAsync(l);
        // By this moment last week: two learning days, six skills passed. This week: one and six.
        Assert.Equal("DOWN", Verdict(page, "LEARNING_DAYS"));
        Assert.Equal((1, 2), (Num(Metric(page, "LEARNING_DAYS"), "current"), Num(Metric(page, "LEARNING_DAYS"), "previous")));
        Assert.Equal("SAME", Verdict(page, "SKILLS_COMPLETED"));
        // Half of last week's first answers were right, and all of this week's.
        Assert.Equal("UP", Verdict(page, "ACCURACY"));
        Assert.Equal((1, 0.5), (Num(Metric(page, "ACCURACY"), "current"), Num(Metric(page, "ACCURACY"), "previous")));

        var trends = page.GetProperty("trends");
        Assert.True(trends.GetProperty("accuracyReady").GetBoolean());
        var weeks = trends.GetProperty("weeks").EnumerateArray().ToList();
        Assert.Equal((2, 1), (Int(weeks[^2], "learningDays"), Int(weeks[^1], "learningDays")));
        Assert.True(weeks[^1].GetProperty("current").GetBoolean());
        // Listening has one week and Speaking none: neither is a line yet.
        Assert.Empty(trends.GetProperty("skillsReady").EnumerateArray());
        Assert.Null(Num(weeks[^1].GetProperty("skills").EnumerateArray().First(s => s.GetProperty("skill").GetString() == "SPEAKING"), "successRate"));

        // Nobody did anything last week: a rise from nothing is not a trend.
        Clock.SkipDays(14);
        Assert.Equal("PREVIOUS_WEEK_QUIET", Why(await ProgressAsync(l), "WORDS_ACTIVATED"));
    }

    // ── Deleting a word ──────────────────────────────────────────────────────

    [SkippableFact]
    public async Task A_deleted_word_leaves_the_counts_and_not_the_work()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Sunday);
        var ids = await AddWordsAsync(l, 2);
        await PlayAsync(l, "reading", right: true);
        await ProgressAsync(l);
        (await l.Client.DeleteAsync($"/api/words/{ids[0]}")).EnsureSuccessStatusCode();

        var page = await ProgressAsync(l);
        Assert.Equal((1, 1), (Int(page.GetProperty("vocabulary"), "added"), Int(page.GetProperty("week"), "wordsAdded")));
        Assert.Equal((1, 1), (Int(Skill(page, "READING"), "eligible"), Int(Skill(page, "READING"), "completed")));
        Assert.Equal(2, Int(page.GetProperty("week"), "skillsCompleted"));
        Assert.Equal((2, 1), (Int(Skill(page, "READING"), "wordsJudged"), Int(page.GetProperty("consistency"), "currentStreak")));
    }

    [SkippableFact]
    public async Task A_learner_sees_only_their_own()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var a = await RegisterAsync();
        var b = await RegisterAsync();
        GoTo(DayOfWeek.Sunday);
        await AddWordsAsync(a, 2);
        await PlayAsync(a, "reading", right: true);
        Assert.Equal(2, Int((await ProgressAsync(a)).GetProperty("vocabulary"), "added"));
        var other = await ProgressAsync(b);
        Assert.Equal(0, Int(other.GetProperty("vocabulary"), "added"));
        Assert.Equal(0, Int(other.GetProperty("totals"), "sessions"));
    }

    [SkippableFact]
    public async Task Opening_the_page_changes_nothing()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Sunday);
        await AddWordsAsync(l, 2);
        await PlayAsync(l, "reading", right: true);
        async Task<(int, int, int)> Rows()
        {
            await using var c = Db.CreateContext();
            return (await c.AnalyticsEvents.CountAsync(e => e.UserId == l.Id), await c.ActivityEvents.CountAsync(e => e.UserId == l.Id),
                await c.WordEvents.CountAsync(e => c.Words.Any(w => w.Id == e.WordId && w.UserId == l.Id)));
        }
        var before = await Rows();
        var first = (await ProgressAsync(l)).GetRawText();
        Assert.Equal(first, (await ProgressAsync(l)).GetRawText());
        Assert.Equal(before, await Rows());
    }
}
