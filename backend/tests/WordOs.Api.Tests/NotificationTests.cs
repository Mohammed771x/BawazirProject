using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WordOs.Api.Tests.Qa;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Notifications;

namespace WordOs.Api.Tests;

/// <summary>
/// The exchange between a phone and the server, and what comes of a
/// notification (ADR-147), over the real API and a real database.
/// </summary>
[Collection(PostgresCollection.Name)]
public class NotificationTests(PostgresFixture db) : QaApiBase(db)
{
    private const string Zone = "Asia/Aden";
    private static readonly TimeSpan Offset = TimeSpan.FromHours(3);

    /// <summary>The next 10:00 in Aden, on a Monday.</summary>
    private void GoToMondayMorning()
    {
        var now = Clock.GetUtcNow().ToOffset(Offset);
        var at = new DateTimeOffset(now.Date.AddHours(10), Offset);
        while (at <= now || at.DayOfWeek != DayOfWeek.Monday) at = at.AddDays(1);
        Clock.Advance(at - now);
    }

    private void GoToHour(int hour)
    {
        var now = Clock.GetUtcNow().ToOffset(Offset);
        var at = new DateTimeOffset(now.Date.AddHours(hour), Offset);
        if (at <= now) at = at.AddDays(1);
        Clock.Advance(at - now);
    }

    private async Task<Learner> LearnerAsync(int words = 0, string language = "en", Learner? registered = null)
    {
        // Before the clock moves: a token stamped in the future is refused.
        var l = registered ?? await RegisterAsync();
        l.Client.DefaultRequestHeaders.AcceptLanguage.Add(new StringWithQualityHeaderValue(language));
        l.Client.DefaultRequestHeaders.Add("X-WordOS-Utc-Offset", "180");
        GoToMondayMorning();
        for (var i = 0; i < words; i++) await AddWordAsync(l, $"w{Guid.NewGuid():N}"[..9], $"معنى {Guid.NewGuid():N}"[..14]);
        return l;
    }

    private static async Task<List<JsonElement>> SyncAsync(
        Learner l, object[]? reports = null, bool allowed = true, bool enabled = true, string zone = Zone)
    {
        var response = await l.Client.PostAsJsonAsync("/api/notifications/sync", new { timeZone = zone, allowed, enabled, reports });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await JsonAsync(response)).GetProperty("notifications").EnumerateArray().ToList();
    }

    private static Guid Id(JsonElement n) => n.GetProperty("id").GetGuid();
    private static string? Str(JsonElement e, string name) => e.GetProperty(name).GetString();

    private async Task<NotificationLog?> LogAsync(Guid id)
    {
        await using var c = Db.CreateContext();
        return await c.NotificationLogs.AsNoTracking().FirstOrDefaultAsync(n => n.Id == id);
    }

    private async Task<List<NotificationEvent>> EventsAsync(Guid notificationId)
    {
        await using var c = Db.CreateContext();
        return await c.NotificationEvents.AsNoTracking().Where(e => e.NotificationId == notificationId)
            .OrderBy(e => e.Timestamp).ThenBy(e => e.EventType).ToListAsync();
    }

    private object Opened(Guid id) => new { id, @event = "OPENED", at = Clock.GetUtcNow() };

    private static async Task<JsonElement> StartReadingAsync(Learner l) =>
        await JsonAsync(await l.Client.PostAsync("/api/sessions/reading/start", null));

    private async Task FinishAsync(Learner l, JsonElement session)
    {
        var id = session.GetProperty("id").GetGuid();
        Dictionary<Guid, string> key;
        await using (var c = Db.CreateContext())
            key = await c.SessionItems.Where(i => i.SessionId == id).ToDictionaryAsync(i => i.Id, i => i.CorrectAnswer);
        var next = session.GetProperty("items")[0].GetProperty("id").GetGuid();
        for (var guard = 0; guard < 100; guard++)
        {
            var reply = await JsonAsync(await l.Client.PostAsJsonAsync($"/api/sessions/{id}/answer", new { itemId = next, answer = key[next] }));
            var after = reply.GetProperty("progress").GetProperty("nextItemId");
            if (after.ValueKind == JsonValueKind.Null) break;
            next = after.GetGuid();
        }
        (await l.Client.PostAsync($"/api/sessions/{id}/complete", null)).EnsureSuccessStatusCode();
    }

    // ── What a phone is given ────────────────────────────────────────────────

    [SkippableFact]
    public async Task A_ready_skill_is_written_out_in_full_and_stored_as_it_was_said()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await LearnerAsync(words: 2);

        var first = (await SyncAsync(l))[0];
        Assert.Equal(("SKILL_READY", "/session/reading"), (Str(first, "type"), Str(first, "deepLink")));
        Assert.Contains("Reading", Str(first, "title"));
        Assert.Contains("2 words", Str(first, "body"));
        Assert.EndsWith("T20:00", Str(first, "localTime"));

        var log = (await LogAsync(Id(first)))!;
        Assert.Equal((NotificationStatus.Scheduled, SkillType.Reading, Str(first, "body")), (log.Status, log.RelatedSkill, log.Body));
        Assert.NotNull(log.CampaignId);
        Assert.NotNull(log.RelatedWordId);
        Assert.Equal(17, log.ScheduledAt.UtcDateTime.Hour);
        Assert.Equal([NotificationEventType.Scheduled], (await EventsAsync(log.Id)).Select(e => e.EventType));
    }

    [SkippableFact]
    public async Task It_is_said_in_the_language_the_phone_is_set_to()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await LearnerAsync(words: 2, language: "ar");
        foreach (var n in await SyncAsync(l))
        {
            Assert.DoesNotMatch("[A-Za-z{}]", Str(n, "title")! + Str(n, "body"));
            Assert.NotEmpty(Str(n, "title")!);
        }
    }

    [SkippableFact]
    public async Task Asking_again_gives_the_same_notifications_by_the_same_ids()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await LearnerAsync(words: 1);
        var ids = (await SyncAsync(l)).Select(Id).ToList();
        Assert.Equal(ids, (await SyncAsync(l)).Select(Id));

        // Two phones at once, or one that asked twice.
        var burst = await BurstAsync(6, _ => l.Client.PostAsJsonAsync("/api/notifications/sync", new { timeZone = Zone }));
        Assert.All(burst, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        await using var c = Db.CreateContext();
        Assert.Equal(ids.Count, await c.NotificationLogs.CountAsync(n => n.UserId == l.Id));
    }

    [SkippableFact]
    public async Task Finishing_the_mission_takes_back_that_days_notification()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await LearnerAsync(words: 2);
        (await l.Client.GetAsync("/api/daily-mission")).EnsureSuccessStatusCode();
        var tonight = (await SyncAsync(l))[0];
        var today = Str(tonight, "localTime")![..10];

        var session = await StartReadingAsync(l);
        var midway = (await SyncAsync(l))[0];
        Assert.Equal(("DAILY_MISSION", today), (Str(midway, "type"), Str(midway, "localTime")![..10]));
        Assert.Contains("2 activities", Str(midway, "body"));

        await FinishAsync(l, session);
        Assert.DoesNotContain(await SyncAsync(l), n => Str(n, "localTime")![..10] == today);
        Assert.Equal(NotificationStatus.Cancelled, (await LogAsync(Id(tonight)))!.Status);
        Assert.Equal(NotificationStatus.Cancelled, (await LogAsync(Id(midway)))!.Status);
    }

    [SkippableFact]
    public async Task A_notification_that_came_is_not_given_again()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await LearnerAsync(words: 1);
        var first = (await SyncAsync(l))[0];

        GoToHour(21);
        var after = await SyncAsync(l);
        Assert.DoesNotContain(after, n => Id(n) == Id(first) || Str(n, "type") == "SKILL_READY");
        // Its time came while the phone held it: sent, though nobody said so.
        var log = (await LogAsync(Id(first)))!;
        Assert.Equal((NotificationStatus.Sent, (DateTimeOffset?)log.ScheduledAt), (log.Status, log.SentAt));
        Assert.Contains(await EventsAsync(log.Id), e => e.EventType == NotificationEventType.Sent && e.Timestamp == log.ScheduledAt);
    }

    [SkippableFact]
    public async Task A_learner_who_never_comes_back_is_still_counted_as_sent()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var other = await RegisterAsync();
        var gone = await LearnerAsync(words: 1);
        var first = Id((await SyncAsync(gone))[0]);
        GoToHour(21);
        await SyncAsync(other);
        Assert.Equal(NotificationStatus.Sent, (await LogAsync(first))!.Status);
    }

    // ── The learner's choices ────────────────────────────────────────────────

    [SkippableFact]
    public async Task The_chosen_time_moves_every_notification_and_stays_chosen()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await LearnerAsync(words: 2);
        await SyncAsync(l);

        var p = await JsonAsync(await l.Client.GetAsync("/api/notifications/preferences"));
        Assert.Equal(("EVENING", "22:00", "07:00", Zone),
            (Str(p, "preferredTime"), Str(p, "quietHoursStart"), Str(p, "quietHoursEnd"), Str(p, "timeZone")));
        Assert.True(p.GetProperty("weeklyFilmAvailable").GetBoolean());

        var saved = await l.Client.PutAsJsonAsync("/api/notifications/preferences", Preferences(time: "AFTERNOON", film: false));
        saved.EnsureSuccessStatusCode();
        Assert.All(await SyncAsync(l), n => Assert.EndsWith("T14:00", Str(n, "localTime")));

        await using var c = Db.CreateContext();
        var row = await c.NotificationPreferences.SingleAsync(x => x.UserId == l.Id);
        Assert.Equal((PreferredTime.Afternoon, false, true), (row.PreferredTime, row.WeeklyFilmNotificationsEnabled, row.SkillNotificationsEnabled));
    }

    [SkippableFact]
    public async Task A_choice_that_could_never_be_kept_is_refused()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await LearnerAsync();
        async Task<string?> CodeOf(object body) => Str((await JsonAsync(
            await l.Client.PutAsJsonAsync("/api/notifications/preferences", body))).GetProperty("error"), "code");
        Assert.Equal("QUIET_HOURS_COVER_TIME", await CodeOf(Preferences(time: "EVENING", from: "19:00")));
        Assert.Equal("INVALID_TIME", await CodeOf(Preferences(time: "NOON")));
        Assert.Equal("INVALID_QUIET_HOURS", await CodeOf(Preferences(from: "25:00")));
    }

    [SkippableFact]
    public async Task Turning_them_off_takes_back_what_was_given_and_is_counted_once()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await LearnerAsync(words: 1);
        var given = await SyncAsync(l);
        Assert.NotEmpty(given);

        for (var i = 0; i < 2; i++)
            (await l.Client.PutAsJsonAsync("/api/notifications/preferences", Preferences(enabled: false))).EnsureSuccessStatusCode();
        Assert.Empty(await SyncAsync(l));
        Assert.Equal(NotificationStatus.Cancelled, (await LogAsync(Id(given[0])))!.Status);

        await using var c = Db.CreateContext();
        Assert.Equal(1, await c.AnalyticsEvents.CountAsync(e => e.UserId == l.Id && e.Name == AnalyticsEventNames.NotificationsTurnedOff));
    }

    [SkippableFact]
    public async Task A_phone_that_refuses_them_is_given_none_and_an_old_switch_is_respected()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var second = await RegisterAsync();
        var refused = await LearnerAsync(words: 1);
        Assert.Empty(await SyncAsync(refused, allowed: false));
        Assert.NotEmpty(await SyncAsync(refused));

        // Off on this phone before the setting moved to the account.
        var off = await LearnerAsync(words: 1, registered: second);
        Assert.Empty(await SyncAsync(off, enabled: false));
        // Asked once: the account answers from then on.
        Assert.Empty(await SyncAsync(off, enabled: true));
    }

    [SkippableFact]
    public async Task The_phones_zone_is_the_one_used_and_an_unknown_one_does_no_harm()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var second = await RegisterAsync();
        var l = await LearnerAsync(words: 1);
        await SyncAsync(l);
        var there = (await SyncAsync(l, zone: "Asia/Kuala_Lumpur"))[0];
        Assert.EndsWith("T20:00", Str(there, "localTime"));
        Assert.Equal(12, (await LogAsync(Id(there)))!.ScheduledAt.UtcDateTime.Hour);

        var odd = await LearnerAsync(words: 1, registered: second);
        Assert.Equal(17, (await LogAsync(Id((await SyncAsync(odd, zone: "Mars/Olympus"))[0])))!.ScheduledAt.UtcDateTime.Hour);
    }

    // ── From the tap to the lesson ───────────────────────────────────────────

    [SkippableFact]
    public async Task A_tap_leads_to_a_lesson_and_the_lesson_to_its_end()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await LearnerAsync(words: 1);
        var id = Id((await SyncAsync(l))[0]);
        GoToHour(21);

        await SyncAsync(l, [Opened(id), new { id, @event = "DELIVERED" }]);
        await SyncAsync(l, [Opened(id)]); // The answer was lost, so it says it again.
        var log = (await LogAsync(id))!;
        Assert.Equal(NotificationStatus.Opened, log.Status);
        Assert.NotNull(log.DeliveredAt);

        var session = await StartReadingAsync(l);
        await StartReadingAsync(l); // Resumed: the same lesson, not a second one.
        await FinishAsync(l, session);

        var events = await EventsAsync(id);
        Assert.Equal([NotificationEventType.Scheduled, NotificationEventType.Sent, NotificationEventType.Delivered,
                NotificationEventType.Opened, NotificationEventType.PracticeStarted, NotificationEventType.PracticeCompleted],
            events.Select(e => e.EventType).Order());
        var started = events.Single(e => e.EventType == NotificationEventType.PracticeStarted);
        Assert.Equal(session.GetProperty("id").GetGuid(), started.SubjectId);
        using var props = JsonDocument.Parse(started.EventProperties!);
        Assert.True(props.RootElement.GetProperty("intended").GetBoolean());

        await using var c = Db.CreateContext();
        Assert.Equal(id, (await c.SkillSessions.SingleAsync(s => s.UserId == l.Id)).NotificationId);
        Assert.Equal(1, await c.AnalyticsEvents.CountAsync(e => e.UserId == l.Id && e.Name == AnalyticsEventNames.NotificationOpened));
    }

    [SkippableFact]
    public async Task Opening_is_not_learning_and_learning_long_after_is_not_credited()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await LearnerAsync(words: 1);
        var id = Id((await SyncAsync(l))[0]);
        GoToHour(21);
        await SyncAsync(l, [Opened(id)]);
        Assert.DoesNotContain(await EventsAsync(id), e => e.EventType == NotificationEventType.PracticeStarted);

        Clock.Advance(TimeSpan.FromHours(25));
        await StartReadingAsync(l);
        Assert.DoesNotContain(await EventsAsync(id), e => e.EventType == NotificationEventType.PracticeStarted);
    }

    [SkippableFact]
    public async Task A_tap_reported_late_still_finds_the_lesson_it_led_to()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await LearnerAsync(words: 1);
        var id = Id((await SyncAsync(l))[0]);
        GoToHour(21);
        var tapped = Clock.GetUtcNow();
        Clock.Advance(TimeSpan.FromMinutes(1));
        await FinishAsync(l, await StartReadingAsync(l));
        Clock.Advance(TimeSpan.FromMinutes(5));

        await SyncAsync(l, [new { id, @event = "OPENED", at = tapped }]);
        var types = (await EventsAsync(id)).Select(e => e.EventType).ToList();
        Assert.Contains(NotificationEventType.PracticeStarted, types);
        Assert.Contains(NotificationEventType.PracticeCompleted, types);
    }

    /// <summary>What a cold start does: the lesson's request overtakes the tap's report.</summary>
    [SkippableFact]
    public async Task A_lesson_left_open_and_picked_up_from_a_tap_is_credited_whichever_is_heard_first()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await LearnerAsync(words: 1);
        var session = await StartReadingAsync(l);
        // The day's mission was never made, so nothing says it was begun.
        var id = Id((await SyncAsync(l)).First(n => Str(n, "type") == "SKILL_READY"));
        GoToHour(21);

        var tapped = Clock.GetUtcNow();
        Clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(session.GetProperty("id").GetGuid(), (await StartReadingAsync(l)).GetProperty("id").GetGuid());
        await SyncAsync(l, [new { id, @event = "OPENED", at = tapped }]);

        var started = Assert.Single(await EventsAsync(id), e => e.EventType == NotificationEventType.PracticeStarted);
        using var props = JsonDocument.Parse(started.EventProperties!);
        Assert.True(props.RootElement.GetProperty("resumed").GetBoolean());
        await FinishAsync(l, session);
        Assert.Contains(await EventsAsync(id), e => e.EventType == NotificationEventType.PracticeCompleted);
    }

    [SkippableFact]
    public async Task One_that_never_went_off_is_a_failure_and_its_duty_may_be_said_again()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await LearnerAsync(words: 1);
        var id = Id((await SyncAsync(l))[0]);
        GoToHour(21);
        var again = await SyncAsync(l, [new { id, @event = "FAILED", reason = "not_fired" }]);
        var log = (await LogAsync(id))!;
        Assert.Equal((NotificationStatus.Failed, "not_fired", (DateTimeOffset?)null), (log.Status, log.FailureReason, log.SentAt));
        Assert.Equal("SKILL_READY", Str(again[0], "type"));
    }

    [SkippableFact]
    public async Task A_phone_with_a_fast_clock_does_not_break_its_own_plan()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await LearnerAsync(words: 1);
        var id = Id((await SyncAsync(l))[0]);
        GoToHour(19); // Eight in the evening, by the phone.
        var after = await SyncAsync(l, [Opened(id)]);
        Assert.Equal(NotificationStatus.Opened, (await LogAsync(id))!.Status);
        Assert.DoesNotContain(after, n => Str(n, "type") == "SKILL_READY");
        Assert.NotEmpty(await SyncAsync(l));
    }

    [SkippableFact]
    public async Task One_learner_cannot_report_on_anothers_notification()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var other = await RegisterAsync();
        var l = await LearnerAsync(words: 1);
        var id = Id((await SyncAsync(l))[0]);
        GoToHour(21);
        await SyncAsync(other, [Opened(id)]);
        Assert.Null((await LogAsync(id))!.OpenedAt);

        Assert.Equal(HttpStatusCode.Unauthorized, (await NewClient().PostAsJsonAsync("/api/notifications/sync", new { })).StatusCode);
    }

    [SkippableFact]
    public async Task What_was_taken_back_and_shown_anyway_is_believed()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await LearnerAsync(words: 1);
        var id = Id((await SyncAsync(l))[0]);
        // Moved to the morning; the answer that says so never reaches the phone.
        (await l.Client.PutAsJsonAsync("/api/notifications/preferences", Preferences(time: "MORNING"))).EnsureSuccessStatusCode();
        await SyncAsync(l);
        Assert.Equal(NotificationStatus.Cancelled, (await LogAsync(id))!.Status);

        GoToHour(21);
        await SyncAsync(l, [Opened(id)]);
        Assert.Equal(NotificationStatus.Opened, (await LogAsync(id))!.Status);
    }

    [SkippableFact]
    public async Task The_films_notification_leads_to_the_film()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var l = await LearnerAsync(words: 2);
        var film = (await SyncAsync(l)).Single(n => Str(n, "type") == "WEEKLY_FILM");
        Assert.Equal("/weekly-film", Str(film, "deepLink"));
        var at = (await LogAsync(Id(film)))!.ScheduledAt;
        Assert.Equal(DayOfWeek.Friday, at.ToOffset(Offset).DayOfWeek);

        Clock.Advance(at.AddMinutes(5) - Clock.GetUtcNow());
        await SyncAsync(l, [Opened(Id(film))]);
        for (var i = 0; i < 100; i++)
        {
            var mission = await JsonAsync(await l.Client.GetAsync("/api/daily-mission"));
            if (Str(mission.GetProperty("film"), "status") == "READY") break;
            await Task.Delay(50);
        }
        // Told only that it ended, which is what a lost first report looks like.
        Assert.Equal(HttpStatusCode.NoContent,
            (await l.Client.PostAsJsonAsync("/api/daily-mission/film/progress", new { stage = "WATCHED" })).StatusCode);
        var types = (await EventsAsync(Id(film))).Select(e => e.EventType).ToList();
        Assert.Contains(NotificationEventType.PracticeStarted, types);
        Assert.Contains(NotificationEventType.PracticeCompleted, types);

        // Seen, so it is not announced again.
        Assert.DoesNotContain(await SyncAsync(l), n => Str(n, "type") == "WEEKLY_FILM" && Str(n, "localTime")![..10] == $"{at.ToOffset(Offset):yyyy-MM-dd}");
    }

    // ── What the Owner sees and changes ──────────────────────────────────────

    /// <summary>Four learners, each stopping one step later than the one before.</summary>
    [SkippableFact]
    public async Task The_report_tells_opening_from_learning_and_one_kind_from_another()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        await using (var c = Db.CreateContext())
            await c.Database.ExecuteSqlRawAsync("DELETE FROM users WHERE \"Role\" = 'User'"); // the figures below are for everybody
        var owner = await RegisterWithRoleAsync("Owner");
        var spare = new List<Learner>();
        for (var i = 0; i < 4; i++) spare.Add(await RegisterAsync());

        var ids = new List<Guid>();
        foreach (var l in spare)
        {
            l.Client.DefaultRequestHeaders.Add("X-WordOS-Utc-Offset", "180");
        }
        GoToMondayMorning();
        foreach (var l in spare)
        {
            await AddWordAsync(l, $"w{Guid.NewGuid():N}"[..9], $"معنى {Guid.NewGuid():N}"[..14]);
            // The third left the lesson open before the notification came.
            if (l == spare[2]) await StartReadingAsync(l);
            ids.Add(Id((await SyncAsync(l))[0]));
        }
        GoToHour(21);
        // 0 ignored it, 1 opened, 2 opened and began, 3 opened, began and finished.
        for (var i = 1; i < 4; i++) await SyncAsync(spare[i], [Opened(ids[i])]);
        await StartReadingAsync(spare[2]);
        await FinishAsync(spare[3], await StartReadingAsync(spare[3]));
        // And the one who opened it and did nothing has had enough.
        (await spare[1].Client.PutAsJsonAsync("/api/notifications/preferences", Preferences(enabled: false))).EnsureSuccessStatusCode();

        var page = await JsonAsync(await owner.Client.GetAsync("/api/admin/intel/notifications?days=7"));
        double? Kpi(string key) => page.GetProperty("kpis").EnumerateArray().Single(k => Str(k, "key") == key).GetProperty("value") is
            { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : null;
        Assert.Equal((4, 3, 0.75, 0.5, 0.25, 0.25),
            (Kpi("notifications_sent"), Kpi("notifications_delivered"), Kpi("notification_ctr"),
                Kpi("notification_to_practice"), Kpi("notification_to_completion"), Kpi("notification_optout_rate")));
        Assert.Equal((2, 1), (Kpi("notification_learners_practised"), Kpi("notification_learners_completed")));

        var totals = page.GetProperty("totals");
        Assert.Equal((2, 2), (totals.GetProperty("learnersStarted").GetInt32(), totals.GetProperty("learnersStartedAfter").GetInt32()));

        JsonElement Type(string type) => page.GetProperty("byType").EnumerateArray().Single(t => Str(t, "type") == type).GetProperty("figures");
        Assert.Equal((4, 3, 2, 2, 1), (Type("SKILL_READY").GetProperty("sent").GetInt32(), Type("SKILL_READY").GetProperty("opened").GetInt32(),
            Type("SKILL_READY").GetProperty("started").GetInt32(), Type("SKILL_READY").GetProperty("intended").GetInt32(),
            Type("SKILL_READY").GetProperty("completed").GetInt32()));
        Assert.Equal(0, Type("WEEKLY_FILM").GetProperty("sent").GetInt32());
        Assert.Equal("SKILL_READY", Str(page.GetProperty("optOut").GetProperty("lastType")[0], "type"));
        // Opened, and learned nothing after.
        Assert.Equal(spare[1].Id, Assert.Single(page.GetProperty("users").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, page.GetProperty("legacy").ValueKind);

        // The dictionary computes the same numbers for decisions.
        var definitions = await JsonAsync(await owner.Client.GetAsync("/api/admin/intel/definitions"));
        Assert.Contains("notification_to_completion", definitions.GetRawText());
    }

    [SkippableFact]
    public async Task The_owner_changes_a_sentence_and_the_next_phone_to_ask_says_it()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var owner = await RegisterWithRoleAsync("Owner");
        var analyst = await RegisterWithRoleAsync("Analyst");
        var l = await LearnerAsync(words: 1);

        var list = await JsonAsync(await owner.Client.GetAsync("/api/admin/intel/notifications/campaigns"));
        var ready = list.GetProperty("campaigns").EnumerateArray()
            .Where(c => Str(c, "situation") == "SKILL_READY" && Str(c, "language") == "en").ToList();
        Assert.Equal(2, ready.Count);
        Assert.Contains("Listening", Str(ready[0], "previewTitle"));

        async Task<HttpStatusCode> Put(Learner who, JsonElement c, string title, bool active = true) =>
            (await who.Client.PutAsJsonAsync($"/api/admin/intel/notifications/campaigns/{Str(c, "id")}",
                new { titleTemplate = title, bodyTemplate = "Go. {words}.", isActive = active })).StatusCode;

        try
        {
            Assert.Equal(HttpStatusCode.Forbidden, await Put(analyst, ready[0], "x"));
            Assert.Equal(HttpStatusCode.Forbidden, await Put(l, ready[0], "x"));
            Assert.Equal(HttpStatusCode.BadRequest, await Put(owner, ready[0], "{streak} days"));
            Assert.Equal(HttpStatusCode.OK, await Put(owner, ready[0], "{skill} now"));
            Assert.Equal(HttpStatusCode.OK, await Put(owner, ready[1], "never", active: false));
            var said = (await SyncAsync(l))[0];
            Assert.Equal(("Reading now", "Go. 1 word."), (Str(said, "title"), Str(said, "body")));
        }
        finally
        {
            await using var c = Db.CreateContext();
            foreach (var row in ready)
            {
                var campaign = await c.NotificationCampaigns.SingleAsync(x => x.Id == row.GetProperty("id").GetGuid());
                campaign.Edit(Str(row, "titleTemplate")!, Str(row, "bodyTemplate")!, true);
            }
            await c.SaveChangesAsync();
        }

        var added = await owner.Client.PostAsJsonAsync("/api/admin/intel/notifications/campaigns", new
        {
            campaignName = $"t{Guid.NewGuid():N}"[..12], situation = "WEEKLY_FILM", language = "en", titleTemplate = "T", bodyTemplate = "B",
        });
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);
        await using var cleanup = Db.CreateContext();
        await cleanup.NotificationCampaigns.Where(x => x.TitleTemplate == "T").ExecuteDeleteAsync();
    }

    [SkippableFact]
    public async Task The_rules_are_the_owners_and_apply_without_a_deploy()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var owner = await RegisterWithRoleAsync("Owner");
        var l = await LearnerAsync(words: 1);
        var before = await JsonAsync(await owner.Client.GetAsync("/api/admin/intel/notifications/settings"));
        var settings = before.GetProperty("settings").EnumerateObject().ToDictionary(p => p.Name, p => (object)p.Value);
        try
        {
            settings["maxPerDay"] = 9;
            Assert.Equal(HttpStatusCode.BadRequest,
                (await owner.Client.PutAsJsonAsync("/api/admin/intel/notifications/settings", settings)).StatusCode);
            settings["maxPerDay"] = 1;
            settings["maxPerWeek"] = 2;
            Assert.Equal(HttpStatusCode.Forbidden,
                (await l.Client.PutAsJsonAsync("/api/admin/intel/notifications/settings", settings)).StatusCode);
            (await owner.Client.PutAsJsonAsync("/api/admin/intel/notifications/settings", settings)).EnsureSuccessStatusCode();
            Assert.Equal(2, (await SyncAsync(l)).Count);
        }
        finally
        {
            await using var c = Db.CreateContext();
            await c.ProductSettings.Where(s => s.Key == "notifications").ExecuteDeleteAsync();
        }
    }

    /// <summary>What the app sends when a learner saves their choices.</summary>
    private static object Preferences(
        string time = "EVENING", bool enabled = true, string from = "22:00", string until = "07:00", bool film = true) => new
    {
        notificationsEnabled = enabled, preferredTime = time, quietHoursStart = from, quietHoursEnd = until,
        skillNotificationsEnabled = true, reviewNotificationsEnabled = true, dailyMissionNotificationsEnabled = true,
        weeklyFilmNotificationsEnabled = film, progressNotificationsEnabled = true,
    };
}
