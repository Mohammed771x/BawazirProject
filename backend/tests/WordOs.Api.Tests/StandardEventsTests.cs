using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WordOs.Api.Admin;
using WordOs.Api.Endpoints;
using WordOs.Api.Tests.Qa;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;

namespace WordOs.Api.Tests;

/// <summary>
/// The event log's promises (ADR-143): a thing that happened once is stored
/// once however it was delivered, looking is not learning, and every official
/// outcome is the server's.
/// </summary>
[Collection(PostgresCollection.Name)]
public class StandardEventsTests(PostgresFixture db) : QaApiBase(db)
{
    private async Task<List<AnalyticsEvent>> EventsOf(Guid userId, string? name = null)
    {
        await using var context = Db.CreateContext();
        return await context.AnalyticsEvents.AsNoTracking()
            .Where(e => e.UserId == userId && (name == null || e.Name == name))
            .OrderBy(e => e.OccurredAt).ThenBy(e => e.Id).ToListAsync();
    }

    private async Task<JsonElement> StartAsync(Learner l, string skill)
    {
        var r = await l.Client.PostAsync($"/api/sessions/{skill}/start", null);
        r.EnsureSuccessStatusCode();
        return await JsonAsync(r);
    }

    private static Guid NextItem(JsonElement session) =>
        session.GetProperty("progress").GetProperty("nextItemId").GetGuid();

    private async Task<JsonElement> ValidationAsync(Guid learnerId)
    {
        var owner = await RegisterWithRoleAsync("Owner");
        return await owner.Client.GetFromJsonAsync<JsonElement>($"/api/admin/intel/validation?days=30&userId={learnerId}");
    }

    private static int CountOf(JsonElement validation, string check) => validation.GetProperty("checks").EnumerateArray()
        .Single(c => c.GetProperty("key").GetString() == check).GetProperty("count").GetInt32();

    private static (double Before, double After) Compared(JsonElement validation, string key)
    {
        var c = validation.GetProperty("comparison").EnumerateArray().Single(x => x.GetProperty("key").GetString() == key);
        return (c.GetProperty("before").GetDouble(), c.GetProperty("after").GetDouble());
    }

    // ── Delivery ─────────────────────────────────────────────────────────────

    [SkippableFact]
    public async Task A_batch_sent_again_is_stored_once()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        var now = Clock.GetUtcNow();
        var batch = new
        {
            appVersion = "1.4.0",
            platform = "android",
            sentAt = now,
            events = new object[]
            {
                new { eventId = Guid.NewGuid(), name = "app_open", at = now, appSessionId = "s1", props = new { cold = true } },
                new { eventId = Guid.NewGuid(), name = "hint_used", at = now, appSessionId = "s1", skill = "SPELLING" },
            },
        };

        // Twelve copies at once, then one more: a phone on a bad connection.
        var burst = await BurstAsync(12, _ => l.Client.PostAsJsonAsync("/api/events", batch));
        Assert.All(burst, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var last = await JsonAsync(await l.Client.PostAsJsonAsync("/api/events", batch));

        Assert.Equal(0, last.GetProperty("accepted").GetInt32());
        Assert.Equal(2, last.GetProperty("duplicates").GetInt32());
        Assert.Equal(30, last.GetProperty("sessionTimeoutMinutes").GetInt32());
        var stored = await EventsOf(l.Id);
        Assert.Equal(["app_open", "hint_used"], stored.Select(e => e.Name).Order());
        Assert.All(stored, e => Assert.Equal("s1", e.AppSessionId));
    }

    [SkippableFact]
    public async Task An_old_build_stuck_reopening_itself_is_one_open()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        var t = Clock.GetUtcNow().AddMinutes(-10);

        // What 1.3.5 sends when notifications are refused: an open every half
        // second, each with a new session id, never a background.
        for (var b = 0; b < 5; b++)
        {
            var events = Enumerable.Range(0, 20).Select(i => new
            {
                name = "app_opened", at = t.AddMilliseconds((b * 20 + i) * 500), appSessionId = Guid.NewGuid().ToString("N")[..16],
                props = new { fromNotification = false },
            });
            (await l.Client.PostAsJsonAsync("/api/events", new { events })).EnsureSuccessStatusCode();
        }
        Assert.Single(await EventsOf(l.Id, "app_open"));

        // Leaving and returning is a real second open, and the same visit.
        (await l.Client.PostAsJsonAsync("/api/events", new
        {
            events = new object[]
            {
                new { name = "app_backgrounded", at = t.AddMinutes(2), durationMs = 400, appSessionId = "x" },
                new { name = "app_opened", at = t.AddMinutes(4), appSessionId = "y" },
            },
        })).EnsureSuccessStatusCode();

        var opens = await EventsOf(l.Id, "app_open");
        Assert.Equal(2, opens.Count);
        var usage = AppUsage.Of(await EventsOf(l.Id), TimeSpan.FromMinutes(30));
        Assert.Equal(2, usage.Opens.Count);
        Assert.Single(usage.Sessions);
    }

    [SkippableFact]
    public async Task A_session_starts_once_and_official_outcomes_cannot_be_sent()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        var now = Clock.GetUtcNow();
        var word = Guid.NewGuid();
        var body = await JsonAsync(await l.Client.PostAsJsonAsync("/api/events", new
        {
            sentAt = now,
            events = new object[]
            {
                new { eventId = Guid.NewGuid(), name = "session_start", at = now, appSessionId = "one" },
                new { eventId = Guid.NewGuid(), name = "session_start", at = now.AddSeconds(1), appSessionId = "one" },
                new { eventId = Guid.NewGuid(), name = "learning_session_started", at = now, sessionId = word },
                new { eventId = Guid.NewGuid(), name = "skill_passed", at = now, wordId = word, skill = "READING" },
                new { eventId = Guid.NewGuid(), name = "word_activated", at = now, wordId = word },
                new { eventId = Guid.NewGuid(), name = "review_completed", at = now, sessionId = word },
            },
        }));
        Assert.Equal(1, body.GetProperty("accepted").GetInt32());
        Assert.Equal(1, body.GetProperty("duplicates").GetInt32());
        Assert.Equal(4, body.GetProperty("rejected").GetInt32());
        Assert.Equal("session_start", Assert.Single(await EventsOf(l.Id)).Name);
    }

    [SkippableFact]
    public async Task An_event_held_back_keeps_its_time_whatever_the_phones_clock_says()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        var now = Clock.GetUtcNow();
        // A phone two years slow, reporting a session that ended three days ago.
        var phone = now.AddYears(-2);
        (await l.Client.PostAsJsonAsync("/api/events", new
        {
            sentAt = phone,
            events = new object[] { new { eventId = Guid.NewGuid(), name = "session_end", at = phone.AddDays(-3), appSessionId = "old" } },
        })).EnsureSuccessStatusCode();
        var e = Assert.Single(await EventsOf(l.Id));
        Assert.Equal(now.AddDays(-3), e.OccurredAt, TimeSpan.FromSeconds(1));
    }

    // ── Learning ─────────────────────────────────────────────────────────────

    [SkippableFact]
    public async Task Opening_the_app_and_a_lesson_is_not_learning_and_answering_is()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        l.Client.DefaultRequestHeaders.Add(RequestOrigin.SessionHeader, "app-1");
        l.Client.DefaultRequestHeaders.Add(RequestOrigin.VersionHeader, "1.4.0");
        l.Client.DefaultRequestHeaders.Add(RequestOrigin.PlatformHeader, "android");
        var word = await AddWordAsync(l, "garden", "حديقة");

        var now = Clock.GetUtcNow();
        (await l.Client.PostAsJsonAsync("/api/events", new
        {
            sentAt = now,
            events = new object[] { new { eventId = Guid.NewGuid(), name = "app_open", at = now, appSessionId = "app-1", props = new { cold = true } } },
        })).EnsureSuccessStatusCode();
        var session = await StartAsync(l, "reading");
        await StartAsync(l, "reading"); // resumed, not started again
        var sessionId = session.GetProperty("id").GetGuid();

        Assert.Single(await EventsOf(l.Id, "practice_started"));
        Assert.Empty(await EventsOf(l.Id, "learning_session_started"));
        var looked = await ValidationAsync(l.Id);
        Assert.Equal((1, 1), Compared(looked, "app_opens"));
        Assert.Equal((1, 0), Compared(looked, "sessions"));
        Assert.Equal(1, CountOf(looked, "opened_not_answered"));

        // Ten copies of the first answer: one attempt, one learning session.
        var item = NextItem(session);
        var answers = await BurstAsync(10, _ => l.Client.PostAsJsonAsync($"/api/sessions/{sessionId}/answer",
            new { itemId = item, answer = "wrong", elapsedMs = 3000 }));
        Assert.Equal(1, answers.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.All(answers.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));

        var attempt = Assert.Single(await EventsOf(l.Id, "skill_attempt_submitted"));
        Assert.Equal(("app-1", "1.4.0", "android", "fail", 1),
            (attempt.AppSessionId, attempt.AppVersion, attempt.Platform, attempt.Result, attempt.Attempt));
        Assert.Equal(sessionId, Assert.Single(await EventsOf(l.Id, "learning_session_started")).SessionId);
        await using (var context = Db.CreateContext())
            Assert.Equal(1, await context.SessionItems.Where(i => i.SessionId == sessionId).SumAsync(i => i.Attempts));

        // Walking away ends it, and it still counts after its row is deleted.
        // (Twenty seconds: the owner signs in below, and a token from further in
        // the future than the clock skew is refused.)
        Clock.Advance(TimeSpan.FromSeconds(20));
        (await l.Client.PostAsync($"/api/sessions/{sessionId}/abandon", null)).EnsureSuccessStatusCode();
        var ended = Assert.Single(await EventsOf(l.Id, "learning_session_ended"));
        Assert.Contains("\"abandoned\"", ended.PropsJson);
        Assert.Equal(20_000, ended.DurationMs!.Value, 2_000.0);

        var after = await ValidationAsync(l.Id);
        Assert.Equal((0, 1), Compared(after, "sessions"));
        foreach (var check in after.GetProperty("checks").EnumerateArray())
            Assert.True(check.GetProperty("status").GetString() != "fail", check.ToString());
        Assert.Equal(word, Assert.Single(await EventsOf(l.Id, "word_added")).WordId);
    }

    [SkippableFact]
    public async Task A_word_is_judged_retried_and_activated_by_the_server_once()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        var word = await AddWordAsync(l, "lantern", "فانوس");

        // Standing at the last skill, judged there once before.
        await using (var context = Db.CreateContext())
        {
            await context.Database.ExecuteSqlAsync($"""UPDATE words SET "CurrentSkill" = 'Writing' WHERE "Id" = {word}""");
            await context.Database.ExecuteSqlAsync($"""UPDATE word_skill_states SET "Status" = 'Passed', "Attempts" = 1 WHERE "WordId" = {word}""");
            await context.Database.ExecuteSqlAsync($"""UPDATE word_skill_states SET "Status" = 'Failed', "AvailableAt" = NULL WHERE "WordId" = {word} AND "Skill" = 'Writing'""");
        }

        var session = await StartAsync(l, "writing");
        var sessionId = session.GetProperty("id").GetGuid();
        var retry = Assert.Single(await EventsOf(l.Id, "skill_retry_started"));
        Assert.Equal((word, SkillType.Writing, 2), (retry.WordId, retry.Skill, retry.Attempt));

        var submitted = await BurstAsync(4, _ => l.Client.PostAsJsonAsync($"/api/sessions/{sessionId}/writing",
            new { itemId = NextItem(session), answer = "I carried a lantern through the dark garden." }));
        Assert.Equal(1, submitted.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Single(await EventsOf(l.Id, "skill_attempt_submitted"));
        Assert.Single(await EventsOf(l.Id, "writing_evaluated"));

        var completed = await BurstAsync(6, _ => l.Client.PostAsync($"/api/sessions/{sessionId}/complete", null));
        Assert.Equal(1, completed.Count(r => r.StatusCode == HttpStatusCode.OK));

        Assert.Equal(2, Assert.Single(await EventsOf(l.Id, "skill_passed")).Attempt);
        Assert.Equal(word, Assert.Single(await EventsOf(l.Id, "word_activated")).WordId);
        Assert.Contains("\"completed\"", Assert.Single(await EventsOf(l.Id, "learning_session_ended")).PropsJson);
        Assert.Empty(await EventsOf(l.Id, "skill_failed"));
    }

    [SkippableFact]
    public async Task A_weekly_review_is_one_learning_session_and_completes_once()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        var word = await AddWordAsync(l, "harbour", "ميناء");
        await using (var context = Db.CreateContext())
            await context.Database.ExecuteSqlAsync($"""UPDATE words SET "AddedAt" = "AddedAt" - interval '20 days' WHERE "Id" = {word}""");

        var review = await JsonAsync(await l.Client.PostAsync("/api/weekly-review/start", null));
        var id = review.GetProperty("id").GetGuid();
        Assert.Empty(await EventsOf(l.Id, "learning_session_started"));

        var item = review.GetProperty("queue")[0].GetProperty("id").GetGuid();
        var answers = await BurstAsync(6, _ => l.Client.PostAsJsonAsync($"/api/weekly-review/{id}/answer", new { itemId = item, answer = "ميناء" }));
        Assert.Equal(1, answers.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Single(await EventsOf(l.Id, "review_answered"));

        await BurstAsync(5, _ => l.Client.PostAsync($"/api/weekly-review/{id}/complete", null));
        Assert.Single(await EventsOf(l.Id, "review_completed"));
        Assert.Single(await EventsOf(l.Id, "learning_session_started"));
        Assert.Single(await EventsOf(l.Id, "learning_session_ended"));
        Assert.Equal((0, 1), Compared(await ValidationAsync(l.Id), "sessions"));
    }

    // ── The validation report ────────────────────────────────────────────────

    [SkippableFact]
    public async Task The_report_finds_what_an_old_build_left_behind_and_the_figures_leave_it_out()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        var t = Clock.GetUtcNow().AddHours(-2);
        var exercise = Guid.NewGuid();
        await using (var context = Db.CreateContext())
        {
            void Add(string name, DateTimeOffset at, int? ms = null, Guid? session = null, AnalyticsSource source = AnalyticsSource.Client) =>
                context.AnalyticsEvents.Add(AnalyticsEvent.Create(l.Id, name, source, at, at, $"id{at.Ticks % 100000}",
                    sessionId: session, skill: session is null ? null : SkillType.Reading, durationMs: ms, screen: session is null ? null : "session", appVersion: "1.3.5"));

            for (var i = 0; i < 300; i++) Add("app_open", t.AddMilliseconds(i * 400));
            Add("skill_attempt_submitted", t.AddMinutes(3), session: exercise, source: AnalyticsSource.Server);
            Add("learning_session_started", t.AddMinutes(3), session: exercise, source: AnalyticsSource.Server);
            // Twenty minutes in another app, with the lesson's clock running.
            Add("app_background", t.AddMinutes(5), ms: 200);
            Add("app_open", t.AddMinutes(25));
            Add("screen_left", t.AddMinutes(27), ms: 26 * 60_000, session: exercise);
            await context.SaveChangesAsync();
        }

        var report = await ValidationAsync(l.Id);
        Assert.Equal(299, CountOf(report, "echoed_opens"));
        Assert.Equal((301, 2), Compared(report, "app_opens"));
        Assert.Equal(1, Compared(report, "app_sessions").After);
        Assert.Equal(1, CountOf(report, "background_in_duration"));
        Assert.Equal(6, Compared(report, "learning_minutes").After, 1);
        Assert.Equal("1.3.5", report.GetProperty("echoesByVersion")[0].GetProperty("version").GetString());

        Assert.Equal(0, CountOf(report, "duplicate_event_ids"));
    }

    [SkippableFact]
    public async Task A_learner_may_not_read_the_report()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await RegisterAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await l.Client.GetAsync("/api/admin/intel/validation")).StatusCode);
    }

    // ── Reading history ──────────────────────────────────────────────────────

    private static readonly DateTimeOffset T = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    private static AnalyticsEvent E(string name, double minute, string? id = null, int? ms = null) =>
        AnalyticsEvent.Create(Guid.Empty, name, AnalyticsSource.Client, T.AddMinutes(minute), T.AddMinutes(minute), id, durationMs: ms);

    private static AppUsage Usage(params AnalyticsEvent[] events) => AppUsage.Of(events, TimeSpan.FromMinutes(30));

    [Fact]
    public void A_short_absence_is_the_same_visit_and_a_long_one_is_not()
    {
        var u = Usage(E("app_open", 0), E("app_background", 5), E("app_open", 15), E("app_background", 20), E("app_open", 60), E("app_background", 61));
        Assert.Equal(3, u.Opens.Count);
        Assert.Equal(2, u.Sessions.Count);
        Assert.Equal(11 * 60_000, u.OnScreenMs(new IntelPeriod(T, T.AddDays(1))), 1);
        Assert.Equal(10 * 60_000, u.PresentMs(T, T.AddMinutes(20)), 1);
    }

    [Fact]
    public void Reading_for_an_hour_without_touching_the_screen_is_one_session()
    {
        var u = Usage(E("app_open", 0, "a"), E("translation_opened", 2, "a"), E("screen_left", 62, "a"), E("app_background", 63, "a"));
        Assert.Single(u.Sessions);
        Assert.Equal(63 * 60_000, u.OnScreenMs(new IntelPeriod(T, T.AddDays(1))), 1);
    }

    [Fact]
    public void An_open_after_a_background_nobody_reported_is_counted_once_the_timeout_has_passed()
    {
        var u = Usage(E("app_open", 0), E("app_open", 1), E("app_open", 45));
        Assert.Equal(2, u.Opens.Count);
        Assert.Single(u.EchoedOpens);
        Assert.Equal(2, u.Sessions.Count);
    }

    [Fact]
    public void A_lesson_after_a_cold_start_nobody_reported_keeps_its_time()
    {
        // Left in the morning; back at noon by a cold start, which older
        // builds did not report; a twelve-minute lesson; the next open days on.
        var lesson = E("screen_left", 312, "b", 12 * 60_000);
        var u = Usage(E("app_open", 0, "a"), E("app_background", 5, "a"), E("translation_opened", 303, "b"), lesson, E("app_open", 5000, "c"));
        Assert.Equal(12 * 60_000, u.PresentMs(T.AddMinutes(300), lesson.OccurredAt), 1);
        Assert.Equal(3, u.Sessions.Count);
        Assert.Equal(2, u.Opens.Count);
    }

    [Fact]
    public void The_first_open_after_an_unreported_arrival_counts_and_its_echoes_do_not()
    {
        var u = Usage(E("translation_opened", 0), E("app_open", 1), E("app_open", 2), E("app_background", 10));
        Assert.Single(u.Opens);
        Assert.Single(u.EchoedOpens);
        Assert.Equal(10 * 60_000, u.OnScreenMs(new IntelPeriod(T, T.AddDays(1))), 1);
    }

    [Fact]
    public void Names_the_app_used_to_send_read_as_the_names_it_uses_now()
    {
        Assert.Equal("app_open", AnalyticsEventNames.Canonical("app_opened"));
        Assert.Equal("app_background", AnalyticsEventNames.Canonical("app_backgrounded"));
        Assert.Equal("skill_attempt_submitted", AnalyticsEventNames.Canonical("answer_submitted"));
        Assert.Equal("hint_used", AnalyticsEventNames.Canonical("hint_used"));
        // The value the migration computes as md5('word_added:…')::uuid.
        Assert.Equal(Guid.Parse("9262a366-d9e6-ef73-c658-bfd0a593bbbf"), AnalyticsEventId.From("word_added", Guid.Empty));
    }
}
