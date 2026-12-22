using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using WordOs.Api.Tests.Qa;
using WordOs.Domain.Common;
using WordOs.Domain.Rewards;

namespace WordOs.Api.Tests;

/// <summary>
/// My WordOS Journey, end to end (ADR-151): real lessons, and rewards worked
/// out by hand from what was played.
/// </summary>
[Collection(PostgresCollection.Name)]
public class RewardTests(PostgresFixture db) : PlayingApiBase(db)
{
    private const string Admin = "/api/admin/intel/rewards";

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static async Task<JsonElement> JourneyAsync(Learner l)
    {
        var response = await l.Client.GetAsync("/api/journey");
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await JsonAsync(response);
    }

    private static int Int(JsonElement e, string name) => e.GetProperty(name).GetInt32();
    private static string? Str(JsonElement e, string name) => e.GetProperty(name).GetString();
    private static bool IsNull(JsonElement e, string name) => e.GetProperty(name).ValueKind == JsonValueKind.Null;
    private static int Xp(JsonElement journey) => Int(journey.GetProperty("xp"), "total");

    private static List<string?> Held(JsonElement journey) => journey.GetProperty("achievements").GetProperty("items").EnumerateArray()
        .Where(a => !IsNull(a, "unlockedAt")).Select(a => Str(a, "key")).ToList();

    private static JsonElement? Item(JsonElement journey, string key) => journey.GetProperty("achievements").GetProperty("items")
        .EnumerateArray().Where(a => Str(a, "key") == key).Select(a => (JsonElement?)a).FirstOrDefault();

    private static async Task SeenAsync(Learner l, JsonElement journey) =>
        Assert.Equal(HttpStatusCode.NoContent, (await l.Client.PostAsJsonAsync("/api/journey/seen",
            new { asOf = journey.GetProperty("celebration").GetProperty("asOf").GetDateTimeOffset() })).StatusCode);

    /// <summary>Runs <paramref name="test"/> with an Owner, and puts every setting back after it.</summary>
    /// <remarks>Before the clock is moved: a token from the future is refused.</remarks>
    private async Task AsOwnerAsync(Func<Learner, Func<Action<JsonObject>, Task<HttpStatusCode>>, Task> test)
    {
        var owner = await RegisterWithRoleAsync("Owner");
        async Task<HttpStatusCode> Change(Action<JsonObject> edit)
        {
            var view = await owner.Client.GetFromJsonAsync<JsonObject>($"{Admin}/settings");
            var settings = view!["settings"]!.AsObject();
            edit(settings);
            return (await owner.Client.PutAsJsonAsync($"{Admin}/settings", settings)).StatusCode;
        }
        try
        {
            await test(owner, Change);
        }
        finally
        {
            await using var c = Db.CreateContext();
            await c.ProductSettings.ExecuteDeleteAsync();
        }
    }

    /// <summary>Everything the pipeline knows about a learner. Rewards may never change it.</summary>
    private async Task<string> LifecycleAsync(Learner l)
    {
        await using var c = Db.CreateContext();
        var words = await c.Words.IgnoreQueryFilters().AsNoTracking().Where(w => w.UserId == l.Id)
            .Include(w => w.Skills).Include(w => w.Events).AsSplitQuery().OrderBy(w => w.Id).ToListAsync();
        var levels = await c.SkillLevels.AsNoTracking().Where(x => x.UserId == l.Id).OrderBy(x => x.Skill).ToListAsync();
        return JsonSerializer.Serialize(new
        {
            words = words.Select(w => new
            {
                w.Id, w.State, w.CurrentSkill, w.ActivatedAt, w.ExposureCount, w.LastReviewedAt, w.ReviewPassedAt,
                skills = w.Skills.OrderBy(s => s.Skill).Select(s => new { s.Skill, s.Status, s.AvailableAt, s.LastAttemptAt }),
                events = w.Events.Count,
            }),
            levels,
        });
    }

    // ── Somebody new ─────────────────────────────────────────────────────────

    [SkippableFact]
    public async Task A_new_learner_has_a_character_and_a_first_goal_and_opening_the_app_earns_nothing()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        for (var i = 0; i < 3; i++)
        {
            (await l.Client.PostAsJsonAsync("/api/events", new
            {
                sessionId = $"s{i}", events = new[] { new { name = "app_open", at = Clock.GetUtcNow(), eventId = Guid.NewGuid() } },
            })).EnsureSuccessStatusCode();
            await l.Client.GetAsync("/api/hub");
            await JourneyAsync(l);
            Clock.SkipDays(1);
        }

        var page = await JourneyAsync(l);
        Assert.Equal(0, Xp(page));
        Assert.Empty(Held(page));
        Assert.True(IsNull(page, "celebration"));
        Assert.Equal(("BEGINNER", "DEVELOPING"), (Str(page.GetProperty("avatar"), "current"), Str(page.GetProperty("avatar"), "next")));
        Assert.Equal((null, "BRONZE"), (Str(page.GetProperty("shield"), "current"), Str(page.GetProperty("shield"), "next")));
        var next = page.GetProperty("nextMilestone");
        Assert.Equal(("ACHIEVEMENT", "WORDS_5", 5), (Str(next, "kind"), Str(next, "key"), Int(next.GetProperty("gaps")[0], "remaining")));
        // The film's questions are on in these tests; the badge is there to be won.
        Assert.NotNull(Item(page, "FIRST_FILM"));
        await using var c = Db.CreateContext();
        Assert.Equal(0, await c.XpTransactions.CountAsync(x => x.UserId == l.Id));
        Assert.Equal(HttpStatusCode.Unauthorized, (await NewClient().GetAsync("/api/journey")).StatusCode);
    }

    // ── Earning, once ────────────────────────────────────────────────────────

    [SkippableFact]
    public async Task A_lesson_pays_for_each_word_once_however_often_and_however_fast_it_is_asked()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Sunday);
        await JourneyAsync(l);
        await AddWordsAsync(l, 5);
        await PlayAsync(l, "reading", right: true);

        // Ten phones ask at once: one of them credits, and all of them agree.
        var pages = await BurstAsync(10, _ => l.Client.GetAsync("/api/journey"));
        Assert.All(pages, p => Assert.Equal(HttpStatusCode.OK, p.StatusCode));
        const int expected = 5 * 10 + 10; // five words read, and the first five words
        foreach (var p in pages) Assert.Equal(expected, Xp(await JsonAsync(p)));

        var page = await JourneyAsync(l);
        Assert.Equal(["WORDS_5"], Held(page));
        Assert.Equal((5, 0, 5, 1), (Int(page.GetProperty("totals"), "wordsAdded"), Int(page.GetProperty("totals"), "activeWords"),
            Int(page.GetProperty("totals"), "skillsCompleted"), Int(page.GetProperty("totals"), "learningDays")));
        var line = page.GetProperty("xp").GetProperty("recent").EnumerateArray().Single(x => Str(x, "reason") == "SKILL_PASSED");
        Assert.Equal((5, 50), (Int(line, "count"), Int(line, "points")));

        // The celebration waits until a phone has shown it, and then is over.
        var news = page.GetProperty("celebration");
        Assert.False(news.GetProperty("first").GetBoolean());
        Assert.Equal((expected, "WORDS_5"), (Int(news, "xp"), Str(news.GetProperty("achievements")[0], "key")));
        Assert.True(IsNull(news, "shield"));
        await SeenAsync(l, page);
        page = await JourneyAsync(l);
        Assert.True(IsNull(page, "celebration"));
        Assert.Equal(expected, Xp(page));

        // Going over the same passage again is practice, and practice pays nothing.
        await PlayAsync(l, "reading", right: true, practice: true);
        await PlayAsync(l, "reading", right: true, practice: true);
        Assert.Equal(expected, Xp(await JourneyAsync(l)));

        await using var c = Db.CreateContext();
        var paid = await c.XpTransactions.Where(x => x.UserId == l.Id).ToListAsync();
        Assert.Equal(6, paid.Count);
        Assert.Equal(paid.Count, paid.DistinctBy(x => x.SourceKey).Count());
        Assert.Equal(1, await c.AnalyticsEvents.CountAsync(e => e.UserId == l.Id && e.Name == "achievement_unlocked"));
    }

    [SkippableFact]
    public async Task Deleting_a_word_and_adding_it_again_is_not_a_second_reward()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Sunday);
        await AddWordsAsync(l, 4);
        var word = await AddWordAsync(l, "harbour", "ميناء");
        await PlayAsync(l, "reading", right: true);
        var earned = Xp(await JourneyAsync(l));

        (await l.Client.DeleteAsync($"/api/words/{word}")).EnsureSuccessStatusCode();
        var page = await JourneyAsync(l);
        Assert.Equal(4, Int(page.GetProperty("totals"), "wordsAdded"));
        Assert.Equal(["WORDS_5"], Held(page)); // never taken back

        Clock.Advance(TimeSpan.FromMinutes(1));
        await AddWordAsync(l, "Harbour", "ميناء");
        await PlayAsync(l, "reading", right: true);
        page = await JourneyAsync(l);
        Assert.Equal(earned, Xp(page));
        Assert.Equal((5, 5), (Int(page.GetProperty("totals"), "wordsAdded"), Int(page.GetProperty("totals"), "skillsCompleted")));
    }

    // ── The whole road, and the pipeline beside it ───────────────────────────

    [SkippableFact]
    public async Task Five_skills_raise_the_shield_and_the_avatar_and_leave_every_word_as_it_was()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Saturday);
        await AddWordsAsync(l, 5);
        foreach (var skill in new[] { "reading", "listening", "speaking", "spelling", "writing" })
        {
            if (skill == "speaking") await SpeakAsync(l); else await PlayAsync(l, skill, right: true);
            Clock.SkipDays(2);
        }
        // An installed app that had no such page until today: nothing has been given yet.
        await using (var c = Db.CreateContext()) Assert.Null(await c.RewardProfiles.FindAsync(l.Id));

        var before = await LifecycleAsync(l);
        var page = await JourneyAsync(l);
        Assert.Equal(before, await LifecycleAsync(l));

        Assert.Equal((5, 5, 25, 5), (Int(page.GetProperty("totals"), "wordsAdded"), Int(page.GetProperty("totals"), "activeWords"),
            Int(page.GetProperty("totals"), "skillsCompleted"), Int(page.GetProperty("totals"), "learningDays")));
        Assert.Equal(["WORDS_5", "ACTIVE_1", "ACTIVE_5", "DAYS_5", "WEEK_CONSISTENT", "FIRST_ACTIVE_30_DAYS"], Held(page));
        // Saturday, Monday, Wednesday, Friday: a week with four days in it.
        const int xp = 25 * 10 + 5 * 50 + 50        // skills, words, the week
                     + 10 + 30 + 50 + 30 + 50 + 100 // the six achievements
                     + 50                           // bronze
                     + 30;                          // developing
        Assert.Equal(xp, Xp(page));

        var shield = page.GetProperty("shield");
        Assert.Equal(("BRONZE", "SILVER"), (Str(shield, "current"), Str(shield, "next")));
        var silver = shield.GetProperty("ranks").EnumerateArray().Single(r => Str(r, "key") == "SILVER");
        Assert.Equal([("WORDS_ADDED", 5, false), ("ACTIVE_WORDS", 5, true), ("SKILLS_COMPLETED", 25, false), ("LEARNING_DAYS", 5, false), ("CONSISTENT_WEEKS", 1, true)],
            silver.GetProperty("requirements").EnumerateArray().Select(r => (Str(r, "metric")!, Int(r, "value"), r.GetProperty("met").GetBoolean())));
        Assert.Equal("DEVELOPING", Str(page.GetProperty("avatar"), "current"));

        // One summary of the past, and the highest of each ladder in it.
        var news = page.GetProperty("celebration");
        Assert.True(news.GetProperty("first").GetBoolean());
        Assert.Equal(("BRONZE", "DEVELOPING", 6, xp), (Str(news.GetProperty("shield"), "key"), Str(news.GetProperty("avatar"), "key"),
            news.GetProperty("achievements").GetArrayLength(), Int(news, "xp")));

        // What is due and when is the same with the page read a hundred times.
        await SeenAsync(l, page);
        Assert.Equal(before, await LifecycleAsync(l));
        await using var context = Db.CreateContext();
        var profile = await context.RewardProfiles.SingleAsync(p => p.UserId == l.Id);
        Assert.Equal((xp, "BRONZE", "DEVELOPING"), (profile.TotalXp, profile.Shield, profile.AvatarStage));
        Assert.Equal(3, await context.RewardSteps.CountAsync(s => s.UserId == l.Id)); // with the first stage
    }

    [SkippableFact]
    public async Task The_week_counts_down_and_the_weekly_challenge_closes_a_cycle_once()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Friday);
        GoTo(DayOfWeek.Saturday);
        await AddWordsAsync(l, 2);
        await PlayAsync(l, "reading", right: true);
        GoTo(DayOfWeek.Sunday);
        await PlayAsync(l, "reading", right: true, practice: true);
        var week = (await JourneyAsync(l)).GetProperty("week");
        Assert.Equal((2, 4, 5), (Int(week, "days"), Int(week, "needed"), Int(week, "daysLeft")));

        GoTo(DayOfWeek.Monday);
        Clock.Advance(TimeSpan.FromHours(1)); // two days after the lesson, and not after the morning
        await PlayAsync(l, "listening", right: true);
        GoTo(DayOfWeek.Tuesday);
        Assert.DoesNotContain("WEEK_CONSISTENT", Held(await JourneyAsync(l)));
        await PlayAsync(l, "reading", right: true, practice: true);
        var page = await JourneyAsync(l);
        Assert.Contains("WEEK_CONSISTENT", Held(page));
        Assert.DoesNotContain("FIRST_WEEKLY_CYCLE", Held(page));

        await using (var context = Db.CreateContext())
            await context.Database.ExecuteSqlAsync($"""UPDATE words SET "AddedAt" = "AddedAt" - interval '20 days' WHERE "UserId" = {l.Id}""");
        await PlayReviewAsync(l, await JsonAsync(await l.Client.PostAsync("/api/weekly-review/start", null)));
        page = await JourneyAsync(l);
        Assert.Contains("FIRST_WEEKLY_CYCLE", Held(page));

        await using var c = Db.CreateContext();
        Assert.Single(await c.XpTransactions.Where(x => x.UserId == l.Id && x.Reason == XpReason.WeeklyReview).ToListAsync());
        Assert.Single(await c.XpTransactions.Where(x => x.UserId == l.Id && x.Reason == XpReason.ConsistentWeek).ToListAsync());
    }

    [SkippableFact]
    public async Task The_mission_and_the_film_pay_when_they_are_finished_and_not_when_they_are_opened()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        GoTo(DayOfWeek.Tuesday);
        await AddWordsAsync(l, 3);
        GoTo(DayOfWeek.Friday);
        JsonElement mission = default;
        for (var i = 0; i < 100; i++)
        {
            mission = await JsonAsync(await l.Client.GetAsync("/api/daily-mission"));
            if (Str(mission.GetProperty("film"), "status") != "GENERATING") break;
            await Task.Delay(50);
        }
        await l.Client.PostAsJsonAsync("/api/daily-mission/film/progress", new { stage = "OPENED" });
        await l.Client.PostAsJsonAsync("/api/daily-mission/film/progress", new { stage = "WATCHED" });
        Assert.Equal(0, Xp(await JourneyAsync(l))); // watched is not finished

        await PlayReviewAsync(l, await JsonAsync(await l.Client.PostAsync("/api/daily-mission/film/review", null)));
        await l.Client.GetAsync("/api/daily-mission");
        var page = await JourneyAsync(l);
        Assert.Contains("FIRST_FILM", Held(page));
        Assert.Equal(40 + 20 + 50, Xp(page)); // the film, the day's mission, and the achievement
    }

    // ── The team's switches ──────────────────────────────────────────────────

    [SkippableFact]
    public async Task What_is_switched_off_is_hidden_and_what_was_earned_comes_back_with_it()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        var analyst = await RegisterWithRoleAsync("Analyst");
        await AsOwnerAsync(async (owner, change) =>
        {
            GoTo(DayOfWeek.Sunday);
            await AddWordsAsync(l, 5);
            Assert.Equal(HttpStatusCode.OK, await change(s =>
            {
                s["xpEnabled"] = false;
                s["shieldsEnabled"] = false;
                s["disabledCategories"] = new JsonArray("WORD_COLLECTION");
            }));
            await PlayAsync(l, "reading", right: true);
            var page = await JourneyAsync(l);
            Assert.True(IsNull(page, "xp") && IsNull(page, "shield"));
            Assert.Empty(Held(page));
            Assert.Null(Item(page, "WORDS_5"));
            Assert.NotNull(Item(page, "ACTIVE_1"));
            Assert.Equal("BEGINNER", Str(page.GetProperty("avatar"), "current"));

            await change(s => s["enabled"] = false);
            page = await JourneyAsync(l);
            Assert.False(page.GetProperty("enabled").GetBoolean());
            Assert.True(IsNull(page, "achievements") && IsNull(page, "avatar") && IsNull(page, "nextMilestone"));

            // Back on, with one reward off and another worth more.
            await change(s =>
            {
                s["enabled"] = true;
                s["xpEnabled"] = true;
                s["disabledCategories"] = new JsonArray();
                foreach (var rule in s["xp"]!.AsArray())
                    if (rule!["reason"]!.GetValue<string>() == "SKILL_PASSED") rule["points"] = 7;
            });
            page = await JourneyAsync(l);
            Assert.Equal(5 * 7 + 10, Xp(page));
            Assert.Equal(["WORDS_5"], Held(page));

            // A new price is for what comes next; what was given stays given.
            await change(s => s["xp"]!.AsArray()[0]!["points"] = 100);
            Assert.Equal(45, Xp(await JourneyAsync(l)));

            Assert.Equal(HttpStatusCode.BadRequest, await change(s => s["shields"]!.AsArray()[1]!["requirements"]!.AsArray()[0]!["target"] = 1));
            var view = await analyst.Client.GetFromJsonAsync<JsonObject>($"{Admin}/settings");
            Assert.False(view!["canEdit"]!.GetValue<bool>());
            Assert.Equal(HttpStatusCode.Forbidden, (await analyst.Client.PutAsJsonAsync($"{Admin}/settings", view["settings"])).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await l.Client.GetAsync($"{Admin}/settings")).StatusCode);
            await using var c = Db.CreateContext();
            Assert.True(await c.AdminAuditEvents.AnyAsync(a => a.ActorId == owner.Id && a.Action == "settings.rewards" && a.Detail!.Contains("shieldsEnabled")));
        });
    }

    [SkippableFact]
    public async Task A_campaign_is_worth_more_on_its_own_days()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        await AsOwnerAsync(async (_, change) =>
        {
            GoTo(DayOfWeek.Sunday);
            var today = DateOnly.FromDateTime(Clock.GetUtcNow().AddHours(3).DateTime);
            await AddWordsAsync(l, 2);
            Assert.Equal(HttpStatusCode.OK, await change(s => s["campaigns"] = new JsonArray(new JsonObject
            {
                ["key"] = "DOUBLE", ["nameAr"] = "نقاط مضاعفة", ["nameEn"] = "Double XP", ["from"] = $"{today:yyyy-MM-dd}", ["to"] = $"{today:yyyy-MM-dd}",
                ["multiplier"] = 2, ["active"] = true, ["reasons"] = new JsonArray("SKILL_PASSED"),
            })));
            await PlayAsync(l, "reading", right: true);
            Assert.Equal("DOUBLE", Str(Assert.Single((await JourneyAsync(l)).GetProperty("campaigns").EnumerateArray()), "key"));
            Clock.SkipDays(2);
            await PlayAsync(l, "listening", right: true);
            var page = await JourneyAsync(l);
            Assert.Equal(2 * 20 + 2 * 10, Xp(page));
            Assert.Empty(page.GetProperty("campaigns").EnumerateArray());
        });
    }

    [SkippableFact]
    public async Task The_team_adds_and_retires_an_achievement_without_a_deploy()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        await AddWordsAsync(l, 3);
        var key = $"T_{Guid.NewGuid():N}"[..20].ToUpperInvariant();
        object Body(bool active = true, int threshold = 3, string metric = "WORDS_ADDED") => new
        {
            category = "SPECIAL", metric, threshold, titleAr = "ثلاث كلمات", titleEn = "Three Words",
            descriptionAr = "أضف ثلاث كلمات.", descriptionEn = "Add three words.", xp = 7, active, sortOrder = 900,
        };

        await AsOwnerAsync(async (owner, _) =>
        {
            try
            {
                foreach (var bad in new[] { Body(threshold: 0), Body(metric: "OPENED_THE_APP") })
                    Assert.Equal(HttpStatusCode.BadRequest, (await owner.Client.PutAsJsonAsync($"{Admin}/achievements/{key}", bad)).StatusCode);
                Assert.Equal(HttpStatusCode.BadRequest, (await owner.Client.PutAsJsonAsync($"{Admin}/achievements/bad-key", Body())).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await l.Client.PutAsJsonAsync($"{Admin}/achievements/{key}", Body())).StatusCode);

                Assert.Equal(HttpStatusCode.NoContent, (await owner.Client.PutAsJsonAsync($"{Admin}/achievements/{key}", Body())).StatusCode);
                var page = await JourneyAsync(l);
                Assert.Equal([key], Held(page));
                Assert.Equal(7, Xp(page));

                var figures = await owner.Client.GetFromJsonAsync<JsonElement>($"{Admin}?days=7&userId={l.Id}");
                Assert.Equal(1, Int(figures.GetProperty("achievements").EnumerateArray().Single(a => Str(a, "key") == key), "holders"));
                double Kpi(string k) => figures.GetProperty("kpis").EnumerateArray().Single(x => Str(x, "key") == k).GetProperty("value").GetDouble();
                Assert.Equal((1, 7), (Kpi("achievements_unlocked"), Kpi("xp_awarded")));

                // Switched off it is out of sight, and the learner's row is kept.
                await owner.Client.PutAsJsonAsync($"{Admin}/achievements/{key}", Body(active: false));
                Assert.Null(Item(await JourneyAsync(l), key));
                await owner.Client.PutAsJsonAsync($"{Admin}/achievements/{key}", Body());
                page = await JourneyAsync(l);
                Assert.Equal([key], Held(page));
                Assert.Equal(7, Xp(page));
            }
            finally
            {
                await using var c = Db.CreateContext();
                await c.UserAchievements.Where(a => a.AchievementKey == key).ExecuteDeleteAsync();
                await c.AchievementDefinitions.Where(a => a.Key == key).ExecuteDeleteAsync();
            }
        });
    }

    [SkippableFact]
    public async Task Deleting_the_account_deletes_its_rewards()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        await AddWordsAsync(l, 5);
        await JourneyAsync(l);
        (await l.Client.PostAsJsonAsync("/api/me/delete", new { password = "correct-horse-battery" })).EnsureSuccessStatusCode();
        await using var c = Db.CreateContext();
        Assert.False(await c.UserAchievements.AnyAsync(a => a.UserId == l.Id) || await c.XpTransactions.AnyAsync(a => a.UserId == l.Id)
            || await c.RewardSteps.AnyAsync(a => a.UserId == l.Id) || await c.RewardProfiles.AnyAsync(a => a.UserId == l.Id));
    }
}
