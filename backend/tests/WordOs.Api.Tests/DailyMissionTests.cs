using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WordOs.Api.Missions;
using WordOs.Api.Tests.Qa;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Missions;

namespace WordOs.Api.Tests;

/// <summary>A screenwriter that uses every word it is given, one line each.</summary>
public sealed class StubFilmScriptWriter : IFilmScriptWriter
{
    public bool Fails { get; set; }
    public int Calls { get; private set; }
    public ScriptRequest? Last { get; private set; }

    public Task<ScriptResult> WriteAsync(ScriptRequest request, CancellationToken ct)
    {
        Calls++;
        Last = request;
        if (Fails) throw new FilmUnavailableException("stub outage");

        var play = new
        {
            title = "A Stub Story",
            title_ar = "قصة",
            premise_ar = "ملخص",
            cast = new[] { new { id = "c1", role = "father", name = "Adam" }, new { id = "c2", role = "girl", name = "Mia" } },
            scenes = new[]
            {
                new
                {
                    place = "kitchen", time = "day",
                    lines = request.Words.Select((w, i) => new
                    {
                        speaker = i % 2 == 0 ? "c1" : "c2", mood = "happy", action = "wave",
                        text = $"Look, I found the {w.Text} at last.", used_words = new[] { w.Text },
                    }).ToArray(),
                },
            },
            questions = new object[]
            {
                new { question = "Where were they?", correct = "In the kitchen", wrong = new[] { "At school", "On a bus", "In a park" } },
                // Two answers the same: not a question that can be asked.
                new { question = "Who spoke?", correct = "Adam", wrong = new[] { "Adam", "Mia", "Mia" } },
            },
        };
        return Task.FromResult(new ScriptResult(JsonSerializer.SerializeToElement(play), "stub", "film-stub", 10, null));
    }
}

/// <summary>The Daily Mission end to end, over the real API (ADR-145, ADR-146).</summary>
[Collection(PostgresCollection.Name)]
public class DailyMissionTests(PostgresFixture db) : QaApiBase(db)
{
    // ── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>Moves the clock forward to this weekday, mid-morning in Riyadh.</summary>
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

    private static async Task<JsonElement> MissionAsync(Learner l)
    {
        var response = await l.Client.GetAsync("/api/daily-mission");
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await JsonAsync(response);
    }

    private static (int Total, int Done, int Left, int Percent) Progress(JsonElement mission)
    {
        var p = mission.GetProperty("progress");
        return (p.GetProperty("total").GetInt32(), p.GetProperty("completed").GetInt32(),
            p.GetProperty("remaining").GetInt32(), p.GetProperty("percentage").GetInt32());
    }

    private static string? Str(JsonElement e, string name) => e.GetProperty(name).GetString();

    private static List<Guid> WordIds(JsonElement owner) =>
        owner.GetProperty("words").EnumerateArray().Select(w => w.GetProperty("wordId").GetGuid()).ToList();

    /// <summary>Starts an official exercise and answers all of it, right or wrong.</summary>
    private async Task<List<Guid>> PlayReadingAsync(Learner l, bool right)
    {
        var session = await JsonAsync(await l.Client.PostAsync("/api/sessions/reading/start", null));
        await AnswerAllAsync(l, session, right);
        var id = session.GetProperty("id").GetGuid();
        (await l.Client.PostAsync($"/api/sessions/{id}/complete", null)).EnsureSuccessStatusCode();
        return session.GetProperty("targetWords").EnumerateArray().Select(w => w.GetProperty("wordId").GetGuid()).ToList();
    }

    private async Task AnswerAllAsync(Learner l, JsonElement session, bool right)
    {
        var id = session.GetProperty("id").GetGuid();
        Dictionary<Guid, string> key;
        await using (var c = Db.CreateContext())
            key = await c.SessionItems.Where(i => i.SessionId == id).ToDictionaryAsync(i => i.Id, i => i.CorrectAnswer);

        var next = session.GetProperty("items")[0].GetProperty("id").GetGuid();
        for (var guard = 0; guard < 200; guard++)
        {
            var reply = await JsonAsync(await l.Client.PostAsJsonAsync($"/api/sessions/{id}/answer",
                new { itemId = next, answer = right ? key[next] : "definitely not this" }));
            var after = reply.GetProperty("progress").GetProperty("nextItemId");
            if (after.ValueKind == JsonValueKind.Null) return;
            next = after.GetGuid();
        }
        Assert.Fail("The session never ended.");
    }

    /// <summary>Plays a round of the review engine to its end.</summary>
    private async Task<JsonElement> PlayReviewAsync(Learner l, JsonElement review, bool right)
    {
        var id = review.GetProperty("id").GetGuid();
        Dictionary<Guid, string> key;
        await using (var c = Db.CreateContext())
            key = await c.WeeklyReviewItems.Where(i => i.ReviewId == id).ToDictionaryAsync(i => i.Id, i => i.CorrectAnswer);

        var next = review.GetProperty("queue")[0];
        for (var guard = 0; guard < 300; guard++)
        {
            var item = next.GetProperty("id").GetGuid();
            Assert.Contains(key[item], next.GetProperty("options").EnumerateArray().Select(o => o.GetString()));
            var reply = await JsonAsync(await l.Client.PostAsJsonAsync($"/api/weekly-review/{id}/answer",
                new { itemId = item, answer = right ? key[item] : "wrong", elapsedMs = 900 }));
            next = reply.GetProperty("nextItem");
            if (next.ValueKind == JsonValueKind.Null) break;
        }
        var done = await l.Client.PostAsync($"/api/weekly-review/{id}/complete", null);
        done.EnsureSuccessStatusCode();
        return await JsonAsync(done);
    }

    /// <summary>
    /// Everything the pipeline knows about a learner, as one string. Whatever a
    /// mission does, this must read the same afterwards.
    /// </summary>
    private async Task<string> LifecycleAsync(Learner l)
    {
        await using var c = Db.CreateContext();
        var words = await c.Words.IgnoreQueryFilters().AsNoTracking().Where(w => w.UserId == l.Id)
            .Include(w => w.Skills).Include(w => w.Events).OrderBy(w => w.Id).ToListAsync();
        var levels = await c.SkillLevels.AsNoTracking().Where(x => x.UserId == l.Id).OrderBy(x => x.Skill).ToListAsync();
        var ids = words.Select(w => w.Id).ToList();
        return JsonSerializer.Serialize(new
        {
            words = words.Select(w => new
            {
                w.Id, w.State, w.CurrentSkill, w.ExposureCount, w.LastReviewedAt, w.ReviewPassedAt, w.ActivatedAt, w.ArchivedAt,
                skills = w.Skills.OrderBy(s => s.Skill).Select(s => new { s.Skill, s.Status, s.AvailableAt, s.Attempts, s.PassedAt, s.FailedAt, s.LastAttemptAt }),
                events = w.Events.Count,
            }),
            levels = levels.Select(x => new { x.Skill, x.UserSelectedLevel, x.SystemAssessedLevel, x.EvaluationSessions, x.AccuracySum }),
            exposures = await c.WordExposures.CountAsync(e => ids.Contains(e.WordId)),
            changes = await c.LevelChanges.CountAsync(x => x.UserId == l.Id),
        });
    }

    private async Task<int> EventsAsync(Learner l, string name)
    {
        await using var c = Db.CreateContext();
        return await c.AnalyticsEvents.CountAsync(e => e.UserId == l.Id && e.Name == name);
    }

    /// <summary>
    /// A learner who got every word wrong on Sunday, on Monday morning: the
    /// two-day gap leaves nothing due, and the words were hard.
    /// </summary>
    private async Task<(Learner L, List<Guid> Words)> StrugglingAsync(int words = 4)
    {
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Sunday);
        var ids = await AddWordsAsync(l, words);
        for (var left = words; left > 0; left -= 10) await PlayReadingAsync(l, right: false);
        GoTo(DayOfWeek.Monday);
        return (l, ids);
    }

    // ── Official duties ──────────────────────────────────────────────────────

    [SkippableFact]
    public async Task Duties_are_organised_and_followed_to_the_end_without_being_told()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Sunday);
        var ids = await AddWordsAsync(l, 4);

        var mission = await MissionAsync(l);
        Assert.Equal("CORE_SKILL_DUTIES", Str(mission, "kind"));
        Assert.Equal((4, 0, 4, 0), Progress(mission));
        var reading = Assert.Single(mission.GetProperty("skills").EnumerateArray());
        Assert.Equal(("READING", "AVAILABLE"), (Str(reading, "skill"), Str(reading, "status")));
        Assert.Equal(ids, WordIds(reading));
        Assert.Equal("READING", Str(mission.GetProperty("recommended"), "skill"));

        // Nothing is reported to the mission: the lesson ends as it always did.
        Assert.Equal(ids.Order(), (await PlayReadingAsync(l, right: true)).Order());

        mission = await MissionAsync(l);
        Assert.Equal((4, 4, 0, 100), Progress(mission));
        Assert.Equal("COMPLETED", Str(mission, "status"));
        Assert.Equal(JsonValueKind.Null, mission.GetProperty("recommended").ValueKind);

        Assert.Equal(1, await EventsAsync(l, AnalyticsEventNames.DailyMissionGenerated));
        Assert.Equal(1, await EventsAsync(l, AnalyticsEventNames.DailyMissionStarted));
        Assert.Equal(4, await EventsAsync(l, AnalyticsEventNames.DailyMissionItemCompleted));
        Assert.Equal(1, await EventsAsync(l, AnalyticsEventNames.DailyMissionCompleted));
    }

    [SkippableFact]
    public async Task A_duty_failed_is_a_duty_done_and_the_pipeline_still_decides_the_rest()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Sunday);
        await AddWordsAsync(l, 2);
        await MissionAsync(l);
        await PlayReadingAsync(l, right: false);
        Assert.Equal((2, 2, 0, 100), Progress(await MissionAsync(l)));

        await using var c = Db.CreateContext();
        Assert.Equal(2, await c.WordSkillStates.CountAsync(s =>
            s.Skill == SkillType.Reading && s.Status == SkillStatus.Failed
            && c.Words.Any(w => w.Id == s.WordId && w.UserId == l.Id)));
    }

    [SkippableFact]
    public async Task Words_due_later_the_same_day_join_the_mission_and_keep_its_progress()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Sunday);
        await AddWordsAsync(l, 3);
        var first = await MissionAsync(l);
        await PlayReadingAsync(l, right: true);
        await AddWordsAsync(l, 2);

        var mission = await MissionAsync(l);
        Assert.Equal(Str(first, "missionId"), Str(mission, "missionId"));
        Assert.Equal((5, 3, 2, 60), Progress(mission));
        Assert.Equal("IN_PROGRESS", Str(mission, "status"));

        await PlayReadingAsync(l, right: true);
        Assert.Equal((5, 5, 0, 100), Progress(await MissionAsync(l)));
        // Finished twice, announced once.
        Assert.Equal(1, await EventsAsync(l, AnalyticsEventNames.DailyMissionCompleted));
    }

    [SkippableFact]
    public async Task A_skill_brings_one_sitting_and_says_how_many_wait()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Sunday);
        var ids = await AddWordsAsync(l, 13);
        var reading = (await MissionAsync(l)).GetProperty("skills")[0];
        Assert.Equal(10, reading.GetProperty("total").GetInt32());
        Assert.Equal(3, reading.GetProperty("waitingAfterThis").GetInt32());
        Assert.Equal(ids.Take(10), WordIds(reading));

        // The list on the card is the list the lesson opens.
        var session = await JsonAsync(await l.Client.PostAsync("/api/sessions/reading/start", null));
        Assert.Equal(ids.Take(10).Order(), session.GetProperty("targetWords").EnumerateArray()
            .Select(w => w.GetProperty("wordId").GetGuid()).Order());
        Assert.Equal("IN_PROGRESS", Str((await MissionAsync(l)).GetProperty("skills")[0], "status"));
    }

    [SkippableFact]
    public async Task Ten_opens_at_once_make_one_mission()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Sunday);
        await AddWordsAsync(l, 2);
        var replies = await BurstAsync(10, _ => l.Client.GetAsync("/api/daily-mission"));
        Assert.Equal("200x10", Histogram(replies));
        await using var c = Db.CreateContext();
        Assert.Equal(1, await c.DailyMissions.CountAsync(m => m.UserId == l.Id));
        Assert.Equal(2, await c.DailyMissionItems.CountAsync(i => c.DailyMissions.Any(m => m.Id == i.MissionId && m.UserId == l.Id)));
        Assert.Equal(1, await EventsAsync(l, AnalyticsEventNames.DailyMissionGenerated));
    }

    [SkippableFact]
    public async Task The_day_is_the_learners_own()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Sunday); // 07:00 UTC
        await AddWordsAsync(l, 1);
        l.Client.DefaultRequestHeaders.Add("X-WordOS-Utc-Offset", "-480");
        var west = DateOnly.Parse(Str(await MissionAsync(l), "date")!);
        l.Client.DefaultRequestHeaders.Remove("X-WordOS-Utc-Offset");
        l.Client.DefaultRequestHeaders.Add("X-WordOS-Utc-Offset", "not a number");
        var fallback = DateOnly.Parse(Str(await MissionAsync(l), "date")!);
        Assert.Equal(DayOfWeek.Saturday, west.DayOfWeek);
        Assert.Equal(west.AddDays(1), fallback);
    }

    [SkippableFact]
    public async Task A_day_begun_and_left_is_abandoned_and_one_never_begun_expires()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Sunday);
        await AddWordsAsync(l, 2);
        await MissionAsync(l);
        GoTo(DayOfWeek.Monday);
        await MissionAsync(l);
        await l.Client.PostAsync("/api/sessions/reading/start", null);
        GoTo(DayOfWeek.Tuesday);
        await MissionAsync(l);

        await using var c = Db.CreateContext();
        Assert.Equal([MissionStatus.Expired, MissionStatus.Abandoned, MissionStatus.Pending],
            await c.DailyMissions.Where(m => m.UserId == l.Id).OrderBy(m => m.MissionDate).Select(m => m.Status).ToListAsync());
        Assert.Equal(1, await EventsAsync(l, AnalyticsEventNames.DailyMissionAbandoned));
    }

    // ── Reinforcement ────────────────────────────────────────────────────────

    [SkippableFact]
    public async Task With_nothing_due_the_hard_words_are_offered_three_ways()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var (l, ids) = await StrugglingAsync();

        // Two of them finished the pipeline since; they were still hard.
        await using (var c = Db.CreateContext())
        {
            var active = ids.Take(2).ToArray();
            await c.Database.ExecuteSqlAsync($"""UPDATE words SET "State"='Active', "CurrentSkill"=NULL WHERE "Id" = ANY({active})""");
        }

        var mission = await MissionAsync(l);
        Assert.Equal(("SUPPLEMENTAL_VOCABULARY_REVIEW", "NO_DUTIES"), (Str(mission, "kind"), Str(mission, "notice")));
        var block = mission.GetProperty("reinforcement");
        Assert.Equal(ids.Order(), WordIds(block).Order());
        Assert.Equal(["ACTIVE", "ACTIVE", "LEARNING", "LEARNING"],
            block.GetProperty("words").EnumerateArray().Select(w => Str(w, "state")!).Order());
        Assert.All(block.GetProperty("words").EnumerateArray(), w => Assert.Equal(3, w.GetProperty("incorrectAttempts").GetInt32()));
        Assert.Equal(["MULTIPLE_CHOICE", "READING", "LISTENING"],
            block.GetProperty("modes").EnumerateArray().Select(m => Str(m, "mode")!));
        Assert.Empty(mission.GetProperty("skills").EnumerateArray());
        Assert.Equal(WordIds(block), WordIds((await MissionAsync(l)).GetProperty("reinforcement")));
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Multiple_choice_is_the_weekly_engine_and_moves_no_word(bool right)
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var (l, ids) = await StrugglingAsync();
        await using (var c = Db.CreateContext())
        {
            var active = ids.Take(2).ToArray();
            await c.Database.ExecuteSqlAsync($"""UPDATE words SET "State"='Active', "CurrentSkill"=NULL WHERE "Id" = ANY({active})""");
        }
        await MissionAsync(l);
        var before = await LifecycleAsync(l);

        var started = await JsonAsync(await l.Client.PostAsJsonAsync("/api/daily-mission/reinforcement", new { mode = "MULTIPLE_CHOICE" }));
        var review = started.GetProperty("review");
        Assert.Equal("REINFORCEMENT", Str(review, "purpose"));
        Assert.True(review.GetProperty("isPractice").GetBoolean());
        var result = await PlayReviewAsync(l, review, right);
        Assert.Equal(right ? 1 : 0, result.GetProperty("weeklyScore").GetDouble());

        Assert.Equal(before, await LifecycleAsync(l));
        Assert.Equal((4, 4, 0, 100), Progress(await MissionAsync(l)));

        await using var after = Db.CreateContext();
        var session = await after.SupplementalReviewSessions.SingleAsync(s => s.UserId == l.Id);
        Assert.Equal((4, right ? 4 : 0, right ? 0 : 4, right ? 100.0 : 0.0, SupplementalReviewStatus.Completed),
            (session.TotalWords, session.CorrectAnswers, session.IncorrectAnswers, session.AccuracyPercentage, session.Status));
        var answers = await after.SupplementalReviewItems.Where(i => i.ReviewSessionId == session.Id).ToListAsync();
        Assert.Equal(right ? 4 : 12, answers.Count); // three tries each when wrong
        Assert.Equal(2, answers.Where(a => a.OriginalWordState == WordState.Active).Select(a => a.WordId).Distinct().Count());

        var history = await after.WordReinforcements.Where(h => h.UserId == l.Id).ToListAsync();
        Assert.Equal(4, history.Count);
        Assert.All(history, h => Assert.Equal(
            (ReinforcementStatus.Completed, 1, (bool?)right, ReinforcementMode.MultipleChoice),
            (h.Status, h.ReviewCount, h.FirstAnswerCorrect, h.ReinforcementMode!.Value)));

        // Not one figure about the weekly review or the skills may see it.
        Assert.Equal(0, await EventsAsync(l, AnalyticsEventNames.ReviewAnswered));
        Assert.Equal(0, await EventsAsync(l, AnalyticsEventNames.ReviewCompleted));
        Assert.Equal(0, await EventsAsync(l, AnalyticsEventNames.SkillPassed));
        Assert.Equal(answers.Count, await EventsAsync(l, AnalyticsEventNames.SupplementalReviewItemAnswered));
        Assert.Equal(1, await EventsAsync(l, AnalyticsEventNames.ReinforcementCompleted));
    }

    [SkippableFact]
    public async Task A_round_left_half_done_is_resumed_and_the_weekly_challenge_leaves_it_alone()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var (l, _) = await StrugglingAsync();
        await MissionAsync(l);
        var review = (await JsonAsync(await l.Client.PostAsJsonAsync("/api/daily-mission/reinforcement", new { mode = "MULTIPLE_CHOICE" }))).GetProperty("review");
        var id = review.GetProperty("id").GetGuid();
        string correct;
        var first = review.GetProperty("queue")[0].GetProperty("id").GetGuid();
        await using (var c = Db.CreateContext()) correct = (await c.WeeklyReviewItems.SingleAsync(i => i.Id == first)).CorrectAnswer;
        await l.Client.PostAsJsonAsync($"/api/weekly-review/{id}/answer", new { itemId = first, answer = correct });
        Assert.Equal((4, 1, 3, 25), Progress(await MissionAsync(l)));

        await l.Client.PostAsync("/api/weekly-review/start", null);
        await l.Client.PostAsync("/api/weekly-review/practice/start", null);

        var again = (await JsonAsync(await l.Client.PostAsJsonAsync("/api/daily-mission/reinforcement", new { mode = "MULTIPLE_CHOICE" }))).GetProperty("review");
        Assert.Equal(id, again.GetProperty("id").GetGuid());
        Assert.Equal((4, 1, 3), (again.GetProperty("totalWords").GetInt32(), again.GetProperty("answered").GetInt32(), again.GetProperty("queue").GetArrayLength()));
    }

    [SkippableTheory]
    [InlineData("READING")]
    [InlineData("LISTENING")]
    public async Task A_passage_is_asked_to_use_the_same_words_and_completes_no_skill(string mode)
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var (l, _) = await StrugglingAsync();
        var mission = await MissionAsync(l);
        var texts = mission.GetProperty("reinforcement").GetProperty("words").EnumerateArray().Select(w => Str(w, "text")!).ToList();
        var before = await LifecycleAsync(l);

        var started = await JsonAsync(await l.Client.PostAsJsonAsync("/api/daily-mission/reinforcement", new { mode }));
        var session = started.GetProperty("session");
        Assert.Equal(texts, Ai.LastReuseWords);
        Assert.Equal(mode, Str(session, "skill"));
        Assert.True(session.GetProperty("isPractice").GetBoolean());
        Assert.Empty(session.GetProperty("targetWords").EnumerateArray());
        Assert.Empty(session.GetProperty("content").GetProperty("targetSpans").EnumerateArray());

        // The same one, not a second passage.
        var calls = Ai.ContentCalls;
        var resumed = (await JsonAsync(await l.Client.PostAsJsonAsync("/api/daily-mission/reinforcement", new { mode }))).GetProperty("session");
        Assert.Equal((Str(session, "id"), calls), (Str(resumed, "id"), Ai.ContentCalls));

        await AnswerAllAsync(l, session, right: true);
        (await l.Client.PostAsync($"/api/sessions/{Str(session, "id")}/complete", null)).EnsureSuccessStatusCode();

        Assert.Equal(before, await LifecycleAsync(l));
        mission = await MissionAsync(l);
        Assert.Equal((4, 4, 0, 100), Progress(mission));
        Assert.Equal(mode, Str(mission.GetProperty("reinforcement"), "selectedMode"));

        // The words are still there to go over another way.
        Assert.Equal(HttpStatusCode.OK, (await l.Client.PostAsJsonAsync("/api/daily-mission/reinforcement", new { mode = "MULTIPLE_CHOICE" })).StatusCode);
    }

    [SkippableFact]
    public async Task A_passage_that_used_none_of_the_words_uses_none_of_them_up()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var (l, ids) = await StrugglingAsync();
        await MissionAsync(l);
        Ai.ReuseActiveWords = false;
        var session = (await JsonAsync(await l.Client.PostAsJsonAsync("/api/daily-mission/reinforcement", new { mode = "READING" }))).GetProperty("session");
        await AnswerAllAsync(l, session, right: true);
        await l.Client.PostAsync($"/api/sessions/{Str(session, "id")}/complete", null);

        Assert.Equal((4, 0, 4, 0), Progress(await MissionAsync(l)));
        await using var c = Db.CreateContext();
        Assert.False(await c.WordReinforcements.AnyAsync(h => h.UserId == l.Id));
        Assert.Equal(4, ids.Count);
    }

    [SkippableFact]
    public async Task Each_mission_brings_the_next_hardest_words_until_the_cooldown_ends()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var (l, ids) = await StrugglingAsync(13);
        // Out of the pipeline, so that nothing is due on any later day either.
        await using (var c = Db.CreateContext())
        {
            var all = ids.ToArray();
            await c.Database.ExecuteSqlAsync($"""UPDATE words SET "State"='Active', "CurrentSkill"=NULL WHERE "Id" = ANY({all})""");
        }

        var monday = WordIds((await MissionAsync(l)).GetProperty("reinforcement"));
        Assert.Equal(10, monday.Count);

        // Looked at and left: nothing was shown, so nothing is used up.
        GoTo(DayOfWeek.Tuesday);
        var mission = await MissionAsync(l);
        Assert.Equal(monday, WordIds(mission.GetProperty("reinforcement")));
        await PlayReviewAsync(l, (await JsonAsync(await l.Client.PostAsJsonAsync("/api/daily-mission/reinforcement",
            new { mode = "MULTIPLE_CHOICE" }))).GetProperty("review"), right: false);

        // Three others are left, and three is what is offered.
        GoTo(DayOfWeek.Wednesday);
        var wednesday = WordIds((await MissionAsync(l)).GetProperty("reinforcement"));
        Assert.Equal(ids.Except(monday).Order(), wednesday.Order());
        await PlayReviewAsync(l, (await JsonAsync(await l.Client.PostAsJsonAsync("/api/daily-mission/reinforcement",
            new { mode = "MULTIPLE_CHOICE" }))).GetProperty("review"), right: false);

        // All used within the week: free lessons, never a repeat.
        GoTo(DayOfWeek.Thursday);
        mission = await MissionAsync(l);
        Assert.Equal(("FREE_PRACTICE", "RECENTLY_REVIEWED"), (Str(mission, "kind"), Str(mission, "notice")));
        Assert.Equal(["READING", "LISTENING"], mission.GetProperty("freePractice").EnumerateArray().Select(x => x.GetString()!));

        // Eight days after Tuesday the first ten may come back.
        GoTo(DayOfWeek.Wednesday);
        var later = WordIds((await MissionAsync(l)).GetProperty("reinforcement"));
        Assert.Equal(monday.Order(), later.Order());
        await using var after = Db.CreateContext();
        Assert.Equal(1, await after.WordReinforcements.Where(h => h.UserId == l.Id).MaxAsync(h => h.ReviewCount));
    }

    [SkippableFact]
    public async Task An_open_official_exercise_is_never_thrown_away_for_reinforcement()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var (l, _) = await StrugglingAsync(2);
        await MissionAsync(l);
        // Words arrive, the official exercise opens; the mission became duties.
        await AddWordsAsync(l, 1);
        var official = Str(await JsonAsync(await l.Client.PostAsync("/api/sessions/reading/start", null)), "id");
        var refused = await l.Client.PostAsJsonAsync("/api/daily-mission/reinforcement", new { mode = "READING" });
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("EXERCISE_OPEN", await refused.Content.ReadAsStringAsync());
        Assert.Equal("CORE_SKILL_DUTIES", Str(await MissionAsync(l), "kind"));
        Assert.Equal(official, Str(await JsonAsync(await l.Client.PostAsync("/api/sessions/reading/start", null)), "id"));
    }

    [SkippableFact]
    public async Task A_learner_with_no_words_is_offered_the_free_lessons()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Sunday);
        var mission = await MissionAsync(l);
        Assert.Equal(("FREE_PRACTICE", "NO_WORDS"), (Str(mission, "kind"), Str(mission, "notice")));
        Assert.Equal(JsonValueKind.Null, mission.GetProperty("missionId").ValueKind);
        Assert.Equal(HttpStatusCode.OK, (await l.Client.PostAsync("/api/sessions/reading/start?practice=true", null)).StatusCode);
        await using var c = Db.CreateContext();
        Assert.False(await c.DailyMissions.AnyAsync(m => m.UserId == l.Id));
    }

    [SkippableFact]
    public async Task A_word_deleted_today_leaves_the_mission()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Sunday);
        var ids = await AddWordsAsync(l, 3);
        await MissionAsync(l);
        (await l.Client.DeleteAsync($"/api/words/{ids[0]}")).EnsureSuccessStatusCode();
        Assert.Equal((2, 0, 2, 0), Progress(await MissionAsync(l)));
        foreach (var id in ids.Skip(1)) await l.Client.DeleteAsync($"/api/words/{id}");
        Assert.Equal("FREE_PRACTICE", Str(await MissionAsync(l), "kind"));
    }

    // ── Friday ───────────────────────────────────────────────────────────────

    private async Task<JsonElement> FilmReadyAsync(Learner l)
    {
        for (var i = 0; i < 100; i++)
        {
            var mission = await MissionAsync(l);
            if (Str(mission.GetProperty("film"), "status") != "GENERATING") return mission;
            await Task.Delay(50);
        }
        throw new TimeoutException("The film was never made.");
    }

    [SkippableFact]
    public async Task Friday_is_the_film_of_the_weeks_words_then_questions_about_it()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Thursday);
        await AddWordsAsync(l, 1); // last week's: in no film of this one
        GoTo(DayOfWeek.Friday);
        GoTo(DayOfWeek.Tuesday);
        var ids = await AddWordsAsync(l, 5);
        GoTo(DayOfWeek.Friday);
        var before = await LifecycleAsync(l);

        // Duties exist — every word is due at Reading — and are not shown.
        var mission = await FilmReadyAsync(l);
        Assert.Equal("WEEKLY_FILM", Str(mission, "kind"));
        Assert.True(mission.GetProperty("isRestDay").GetBoolean());
        Assert.Empty(mission.GetProperty("skills").EnumerateArray());
        var film = mission.GetProperty("film");
        Assert.Equal(("READY", "LOCKED"), (Str(film, "status"), Str(film, "reviewStatus")));
        Assert.Equal(ids, WordIds(film));
        Assert.Equal((6, 0, 6, 0), Progress(mission)); // the film, and five words

        Assert.Equal(HttpStatusCode.Conflict, (await l.Client.PostAsync("/api/daily-mission/film/review", null)).StatusCode);

        var content = await l.Client.GetFromJsonAsync<JsonElement>("/api/daily-mission/film");
        var line = content.GetProperty("scenes")[0].GetProperty("lines")[0];
        Assert.Equal("audio/mpeg", Str(line, "mimeType"));
        Assert.True(line.GetProperty("highlights").GetArrayLength() == 1);
        Assert.False(content.TryGetProperty("questions", out _)); // no answers given away

        foreach (var stage in new[] { "OPENED", "OPENED", "WATCHED", "WATCHED" })
            Assert.Equal(HttpStatusCode.NoContent, (await l.Client.PostAsJsonAsync("/api/daily-mission/film/progress", new { stage })).StatusCode);
        Assert.Equal((6, 1, 5, 16), Progress(await MissionAsync(l)));

        var review = await JsonAsync(await l.Client.PostAsync("/api/daily-mission/film/review", null));
        var kinds = review.GetProperty("queue").EnumerateArray().Select(q => Str(q, "kind")!).ToList();
        Assert.Equal("STORY", kinds[0]);
        Assert.Equal(6, kinds.Count); // the one askable story question, and five words
        Assert.Contains("GAP", kinds);
        Assert.Contains("CONTEXT", kinds);
        await PlayReviewAsync(l, review, right: true);

        mission = await MissionAsync(l);
        Assert.Equal((6, 6, 0, 100), Progress(mission));
        Assert.Equal("COMPLETED", Str(mission.GetProperty("film"), "reviewStatus"));
        Assert.Equal(before, await LifecycleAsync(l));
        Assert.Equal(1, Root!.Film.Calls);

        foreach (var name in new[]
                 {
                     AnalyticsEventNames.WeeklyFilmGenerated, AnalyticsEventNames.WeeklyFilmViewed, AnalyticsEventNames.WeeklyFilmCompleted,
                     AnalyticsEventNames.WeeklyFilmReviewStarted, AnalyticsEventNames.WeeklyFilmReviewCompleted, AnalyticsEventNames.DailyMissionCompleted,
                 })
            Assert.Equal(1, await EventsAsync(l, name));
        Assert.Equal(0, await EventsAsync(l, AnalyticsEventNames.SupplementalReviewCompleted));

        await using var c = Db.CreateContext();
        Assert.Equal(5, await c.WordReinforcements.CountAsync(h => h.UserId == l.Id && h.SourceType == ReinforcementSource.WeeklyFilm));
        Assert.Equal(1, await c.WeeklyFilms.CountAsync(f => f.UserId == l.Id));

        // Saturday: the pipeline's duties are where they were.
        GoTo(DayOfWeek.Saturday);
        Assert.Equal("CORE_SKILL_DUTIES", Str(await MissionAsync(l), "kind"));
    }

    [SkippableFact]
    public async Task A_week_without_words_has_no_film_and_falls_back_to_reinforcement()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var empty = await RegisterAsync(); // before the clock moves: a token from the future is refused
        var (l, ids) = await StrugglingAsync();
        GoTo(DayOfWeek.Saturday); // the next learning week begins
        GoTo(DayOfWeek.Friday);
        var mission = await MissionAsync(l);
        Assert.Equal(("SUPPLEMENTAL_VOCABULARY_REVIEW", "NO_WEEKLY_WORDS"), (Str(mission, "kind"), Str(mission, "notice")));
        Assert.Equal(ids.Order(), WordIds(mission.GetProperty("reinforcement")).Order());
        Assert.Equal(0, Root!.Film.Calls);

        Assert.Equal(("FREE_PRACTICE", "NO_WEEKLY_WORDS"),
            (Str(await MissionAsync(empty), "kind"), Str(await MissionAsync(empty), "notice")));
    }

    [SkippableFact]
    public async Task With_the_film_off_friday_is_a_day_like_any_other()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        Assert.False(new DailyMissionSettings().FilmEnabled); // as it ships
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Friday);
        await AddWordsAsync(l, 2);
        await using (var c = Db.CreateContext())
        {
            c.ProductSettings.Add(ProductSetting.Create("daily_mission", "{\"filmEnabled\":false}", l.Id, DateTimeOffset.UtcNow));
            await c.SaveChangesAsync();
        }

        try
        {
            var mission = await MissionAsync(l);
            Assert.Equal("CORE_SKILL_DUTIES", Str(mission, "kind"));
            Assert.False(mission.GetProperty("isRestDay").GetBoolean());
            Assert.Equal(0, Root!.Film.Calls);

            // Nor is the learner asked whether to be told about it (ADR-147).
            var choices = await JsonAsync(await l.Client.GetAsync("/api/notifications/preferences"));
            Assert.False(choices.GetProperty("weeklyFilmAvailable").GetBoolean());
        }
        finally
        {
            await using var c = Db.CreateContext();
            await c.ProductSettings.ExecuteDeleteAsync();
        }
    }

    [SkippableFact]
    public async Task Words_added_after_the_film_was_made_are_in_the_next_one()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Friday);
        var first = await AddWordsAsync(l, 2);
        Assert.Equal(first, WordIds((await FilmReadyAsync(l)).GetProperty("film")));
        var late = await AddWordsAsync(l, 1);
        Assert.Equal(first, WordIds((await MissionAsync(l)).GetProperty("film")));
        GoTo(DayOfWeek.Monday);
        var monday = await AddWordsAsync(l, 1);
        GoTo(DayOfWeek.Friday);
        Assert.Equal(late.Concat(monday), WordIds((await FilmReadyAsync(l)).GetProperty("film")));
    }

    [SkippableFact]
    public async Task A_film_that_cannot_be_made_still_leaves_a_day()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        Root!.Film.Fails = true;
        GoTo(DayOfWeek.Friday);
        await AddWordsAsync(l, 3);
        var film = (await FilmReadyAsync(l)).GetProperty("film");
        Assert.Equal(("FAILED", "AVAILABLE"), (Str(film, "status"), Str(film, "reviewStatus")));
        Assert.True(film.GetProperty("canRetry").GetBoolean());

        Root.Film.Fails = false;
        Assert.Equal(HttpStatusCode.OK, (await l.Client.PostAsync("/api/daily-mission/film", null)).StatusCode);
        Assert.Equal("READY", Str((await FilmReadyAsync(l)).GetProperty("film"), "status"));

        // Silent is still a film.
        await using var c = Db.CreateContext();
        Assert.Equal(2, (await c.WeeklyFilms.SingleAsync(f => f.UserId == l.Id)).Attempts);
    }

    // ── The Owner's side ─────────────────────────────────────────────────────

    [SkippableFact]
    public async Task The_owner_changes_the_rules_and_an_analyst_may_only_look()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var owner = await RegisterWithRoleAsync("Owner");
        var analyst = await RegisterWithRoleAsync("Analyst");
        const string route = "/api/admin/intel/missions/settings";
        try
        {
            var view = await owner.Client.GetFromJsonAsync<JsonElement>(route);
            var settings = view.GetProperty("settings").Deserialize<Dictionary<string, object>>()!;
            Assert.Equal("FRIDAY", settings["restDay"].ToString());
            Assert.False((await analyst.Client.GetFromJsonAsync<JsonElement>(route)).GetProperty("canEdit").GetBoolean());

            settings["reinforcementWords"] = 2;
            settings["modes"] = new[] { "READING" };
            Assert.Equal(HttpStatusCode.Forbidden, (await analyst.Client.PutAsJsonAsync(route, settings)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await owner.Client.PutAsJsonAsync(route, settings)).StatusCode);

            var (l, _) = await StrugglingAsync(4);
            var block = (await MissionAsync(l)).GetProperty("reinforcement");
            Assert.Equal(2, WordIds(block).Count);
            Assert.Equal("READING", Str(Assert.Single(block.GetProperty("modes").EnumerateArray()), "mode"));
            Assert.Equal(HttpStatusCode.Conflict, (await l.Client.PostAsJsonAsync("/api/daily-mission/reinforcement", new { mode = "LISTENING" })).StatusCode);

            settings["reinforcementWords"] = 500;
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.Client.PutAsJsonAsync(route, settings)).StatusCode);

            settings["reinforcementWords"] = 10;
            settings["enabled"] = false;
            await owner.Client.PutAsJsonAsync(route, settings);
            Assert.False((await MissionAsync(l)).GetProperty("enabled").GetBoolean());

            await using var c = Db.CreateContext();
            Assert.True(await c.AdminAuditEvents.AnyAsync(a => a.ActorId == owner.Id && a.Action == "settings.missions" && a.Detail!.Contains("reinforcementWords")));
        }
        finally
        {
            await using var c = Db.CreateContext();
            await c.ProductSettings.ExecuteDeleteAsync();
        }
    }

    [SkippableFact]
    public async Task The_figures_come_from_what_happened_and_the_skills_do_not_see_them()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var owner = await RegisterWithRoleAsync("Owner");
        var (l, _) = await StrugglingAsync();
        await MissionAsync(l);
        await PlayReviewAsync(l, (await JsonAsync(await l.Client.PostAsJsonAsync("/api/daily-mission/reinforcement", new { mode = "MULTIPLE_CHOICE" }))).GetProperty("review"), right: true);

        var page = await owner.Client.GetFromJsonAsync<JsonElement>($"/api/admin/intel/missions?days=7&userId={l.Id}");
        double? Kpi(string key) => page.GetProperty("kpis").EnumerateArray().Single(k => Str(k, "key") == key)
            .GetProperty("value") is { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : null;
        Assert.Equal((1, 1, 4, 1, 4, 1), (Kpi("missions_generated"), Kpi("mission_completion_rate"), Kpi("mission_items_completed"),
            Kpi("supplemental_accuracy"), Kpi("difficult_words_reinforced"), Kpi("reinforcement_multiple_choice")));
        Assert.Equal(0, Kpi("reinforcement_reading"));
        Assert.Null(Kpi("film_engagement")); // no film is not a film nobody watched

        // The event log is whole: nothing missing a session, a word or a name.
        var checks = (await owner.Client.GetFromJsonAsync<JsonElement>("/api/admin/intel/validation?days=7")).GetProperty("checks");
        Assert.All(checks.EnumerateArray().Where(c => Str(c, "key") is "missing_required" or "unknown_names"),
            c => Assert.Equal(0, c.GetProperty("count").GetInt32()));
    }

    // ── Edges ────────────────────────────────────────────────────────────────

    [SkippableFact]
    public async Task Nonsense_is_refused_and_another_learners_day_is_out_of_reach()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        Assert.Equal(HttpStatusCode.Unauthorized, (await NewClient().GetAsync("/api/daily-mission")).StatusCode);

        var other = await RegisterAsync();
        var (l, _) = await StrugglingAsync(2);
        await MissionAsync(l);
        Assert.Equal(HttpStatusCode.BadRequest, (await l.Client.PostAsJsonAsync("/api/daily-mission/reinforcement", new { mode = "WRITING" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await l.Client.PostAsJsonAsync("/api/daily-mission/film/progress", new { stage = "SKIPPED" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await l.Client.GetAsync("/api/daily-mission/film")).StatusCode);

        var review = (await JsonAsync(await l.Client.PostAsJsonAsync("/api/daily-mission/reinforcement", new { mode = "MULTIPLE_CHOICE" }))).GetProperty("review");
        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.PostAsync($"/api/weekly-review/{Str(review, "id")}/complete", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await other.Client.PostAsJsonAsync("/api/daily-mission/reinforcement", new { mode = "MULTIPLE_CHOICE" })).StatusCode);
    }

    [SkippableFact]
    public async Task The_same_answer_twice_at_once_counts_once()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var (l, _) = await StrugglingAsync(2);
        await MissionAsync(l);
        var review = (await JsonAsync(await l.Client.PostAsJsonAsync("/api/daily-mission/reinforcement", new { mode = "MULTIPLE_CHOICE" }))).GetProperty("review");
        var item = Str(review.GetProperty("queue")[0], "id");
        var replies = await BurstAsync(5, _ => l.Client.PostAsJsonAsync($"/api/weekly-review/{Str(review, "id")}/answer", new { itemId = item, answer = "wrong" }));
        Assert.Equal("200x1,409x4", Histogram(replies));
        await using var c = Db.CreateContext();
        Assert.Equal(1, (await c.SupplementalReviewSessions.SingleAsync(s => s.UserId == l.Id)).IncorrectAnswers);
        Assert.Equal(1, await c.WordReinforcements.CountAsync(h => h.UserId == l.Id));
    }

    [SkippableFact]
    public async Task Deleting_the_account_takes_its_missions_with_it()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var (l, _) = await StrugglingAsync(2);
        await MissionAsync(l);
        await PlayReviewAsync(l, (await JsonAsync(await l.Client.PostAsJsonAsync("/api/daily-mission/reinforcement", new { mode = "MULTIPLE_CHOICE" }))).GetProperty("review"), true);
        var gone = await l.Client.PostAsJsonAsync("/api/me/delete", new { password = "correct-horse-battery" });
        Assert.True(gone.IsSuccessStatusCode, await gone.Content.ReadAsStringAsync());
        await using var c = Db.CreateContext();
        Assert.False(await c.DailyMissions.AnyAsync(m => m.UserId == l.Id));
        Assert.False(await c.WordReinforcements.AnyAsync(h => h.UserId == l.Id));
        Assert.False(await c.SupplementalReviewSessions.AnyAsync(s => s.UserId == l.Id));
    }
}
