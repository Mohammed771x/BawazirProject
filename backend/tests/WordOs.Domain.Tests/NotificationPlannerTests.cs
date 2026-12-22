using WordOs.Domain.Common;
using WordOs.Domain.Missions;
using WordOs.Domain.Notifications;
using WordOs.Domain.Words;

namespace WordOs.Domain.Tests;

/// <summary>Which notification a learner gets, and which they do not (ADR-147).</summary>
public class NotificationPlannerTests
{
    private static readonly WordOsConfiguration Config = new();
    private static readonly TimeZoneInfo Aden = TimeZoneInfo.FindSystemTimeZoneById("Asia/Aden");
    private static readonly Guid User = Guid.CreateVersion7();

    /// <summary>Monday 21 December 2026, 10:00 in Aden.</summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 7, 0, 0, TimeSpan.Zero);

    /// <summary>A new word, waiting at the first skill since <paramref name="added"/>.</summary>
    private static Word NewWord(DateTimeOffset? added = null) => Word.Add(
        User, $"s-{Guid.NewGuid():N}", "word", "كلمة", "a word", "n", CefrLevel.B1, Config, added ?? Now.AddHours(-1));

    /// <summary>A word that passed the first <paramref name="skills"/> skills, the last of them just now.</summary>
    private static Word Passed(int skills, DateTimeOffset at)
    {
        var word = NewWord(at.AddDays(-30));
        for (var i = 0; i < skills; i++)
            word.ApplySessionResult(Config.SkillsOrder[i], true, Config, at.AddDays(-Config.SkillIntervalDays * (skills - 1 - i)));
        return word;
    }

    private sealed record Case
    {
        public List<Word> Words { get; init; } = [];
        public int? Owned { get; init; }
        public HashSet<SkillType> Judged { get; init; } = [];
        public int Sitting { get; init; } = 10;
        public List<DateTimeOffset> Ripe { get; init; } = [];
        public bool Reviewed { get; init; }
        public MissionToday? Mission { get; init; }
        public string[] Difficult { get; init; } = [];
        public DateOnly? Film { get; init; }
        public NotificationSettings Settings { get; init; } = new();
        public Action<NotificationPreferences>? Prefer { get; init; }
        public List<PastNotification> Past { get; init; } = [];
        public TimeZoneInfo Zone { get; init; } = Aden;
        public Func<NotificationSituation, bool> CanSay { get; init; } = _ => true;
        public DateTimeOffset At { get; init; } = Now;

        public IReadOnlyList<PlannedNotification> Plan()
        {
            var preferences = NotificationPreferences.Create(User, Settings, "Asia/Aden", At);
            Prefer?.Invoke(preferences);
            return NotificationPlanner.Plan(
                new PlannerFacts(Words, Owned ?? Words.Count, Judged, _ => Sitting, Ripe, Reviewed, true, Mission,
                    _ => Difficult.Select(t => (Guid.NewGuid(), t)).ToList(),
                    day => day == Film ? new FilmDay("20261219", null) : null),
                preferences, Settings, Config, Zone, Past, CanSay, At);
        }
    }

    private static void Prefer(
        NotificationPreferences p, PreferredTime time = PreferredTime.Evening, bool enabled = true, int quietFrom = 22,
        int quietUntil = 7, bool skill = true, bool review = true, bool mission = true, bool film = true, bool progress = true) =>
        p.Change(enabled, time, new TimeOnly(quietFrom, 0), new TimeOnly(quietUntil, 0), skill, review, mission, film, progress, Now);

    private static MissionToday Mission(MissionStatus status, int remaining = 2) =>
        new(Guid.NewGuid(), MissionType.CoreSkillDuties, status, remaining);

    // ── A. A skill is ready ──────────────────────────────────────────────────

    [Fact]
    public void A_skill_that_opens_in_two_days_is_announced_in_two_days_with_its_count()
    {
        var plan = new Case { Words = [Passed(1, Now), Passed(1, Now)] }.Plan();

        var first = plan[0];
        Assert.Equal(NotificationSituation.SkillReady, first.Situation);
        Assert.Equal((Config.SkillsOrder[1], 2), (first.Values.Skill, first.Values.Count));
        // Due at 10:00 on the 23rd, so the evening of the 23rd and not before.
        Assert.Equal(new DateTime(2026, 12, 23, 20, 0, 0), first.Local);
    }

    [Fact]
    public void The_same_waiting_words_are_not_announced_as_ready_twice()
    {
        var plan = new Case { Words = [NewWord(), NewWord()] }.Plan();

        Assert.Single(plan, p => p.Situation == NotificationSituation.SkillReady);
        // The days after say what is still true: the day has a mission in it.
        Assert.All(plan.Skip(1), p => Assert.Equal(NotificationSituation.MissionWaiting, p.Situation));
        Assert.Equal(plan.Count, plan.Select(p => p.DutyKey).Distinct().Count());
    }

    [Fact]
    public void The_count_is_one_lessons_and_not_the_backlog()
    {
        // The hub says six, the lesson opens six; a notification saying
        // thirteen would be about neither.
        var plan = new Case { Words = Enumerable.Range(0, 13).Select(_ => NewWord()).ToList(), Sitting = 6 }.Plan();
        Assert.Equal(6, plan[0].Values.Count);
    }

    [Fact]
    public void A_skill_practised_today_is_not_announced_today()
    {
        var word = NewWord();
        var plan = new Case { Words = [word], Judged = [Config.FirstSkill] }.Plan();
        Assert.DoesNotContain(plan, p => p.Local.Date == new DateTime(2026, 12, 21) && p.Situation == NotificationSituation.SkillReady);
    }

    // ── B. The daily mission ─────────────────────────────────────────────────

    [Fact]
    public void A_finished_mission_is_the_end_of_that_day_and_only_that_day()
    {
        var plan = new Case
        {
            Words = [NewWord(), NewWord()], Mission = Mission(MissionStatus.Completed, 0), Ripe = [Now.AddDays(-1)],
        }.Plan();

        Assert.NotEmpty(plan);
        Assert.All(plan, p => Assert.True(p.Local.Date > new DateTime(2026, 12, 21)));
    }

    [Fact]
    public void A_mission_left_half_way_says_how_much_is_left_before_anything_else()
    {
        var mission = Mission(MissionStatus.InProgress, 3);
        var first = new Case { Words = [NewWord()], Mission = mission }.Plan()[0];
        Assert.Equal((NotificationSituation.MissionUnfinished, 3, (Guid?)mission.Id),
            (first.Situation, first.Values.Count, first.MissionId));
    }

    // ── C. Review ────────────────────────────────────────────────────────────

    [Fact]
    public void A_ripe_challenge_is_announced_when_it_opens_and_not_every_day_after()
    {
        // Nothing else to say all week, and it stays open all week.
        var plan = new Case { Owned = 3, Ripe = [Now.AddDays(1)] }.Plan();

        Assert.All(plan, p => Assert.Equal(NotificationSituation.ReviewChallenge, p.Situation));
        Assert.Equal([22, 25], plan.Select(p => p.Local.Day));
    }

    [Fact]
    public void Difficult_words_are_named_on_a_day_with_nothing_due_and_only_then()
    {
        var quiet = new Case { Owned = 9, Difficult = ["borrow", "increase", "reliable", "rough"] }.Plan();
        Assert.Equal(NotificationSituation.ReviewDifficult, quiet[0].Situation);
        Assert.Equal(["borrow", "increase", "reliable"], quiet[0].Values.WordList);

        var busy = new Case { Words = [NewWord()], Difficult = ["borrow"] }.Plan();
        Assert.DoesNotContain(busy, p => p.Situation == NotificationSituation.ReviewDifficult);
    }

    // ── D. The film ──────────────────────────────────────────────────────────

    [Fact]
    public void The_film_is_announced_on_its_day_ahead_of_everything_else()
    {
        var friday = new DateOnly(2026, 12, 25);
        var plan = new Case { Words = [NewWord()], Ripe = [Now], Film = friday }.Plan();
        Assert.Equal(NotificationSituation.WeeklyFilm, plan.Single(p => DateOnly.FromDateTime(p.Local) == friday).Situation);
        Assert.Single(plan, p => p.Situation == NotificationSituation.WeeklyFilm);
    }

    // ── E. Progress ──────────────────────────────────────────────────────────

    [Fact]
    public void Words_at_the_last_skill_are_spoken_of_as_nearly_there()
    {
        var words = new List<Word> { Passed(4, Now.AddDays(-3)), Passed(4, Now.AddDays(-3)) };
        var plan = new Case { Words = words }.Plan();
        Assert.Equal(NotificationSituation.SkillReady, plan[0].Situation);
        Assert.Equal(NotificationSituation.AlmostActive, plan[1].Situation);
        Assert.Equal((Config.SkillsOrder[^1], 2), (plan[1].Values.Skill, plan[1].Values.Count));
        // And not again for three days.
        Assert.Equal(NotificationSituation.MissionWaiting, plan[2].Situation);
    }

    [Fact]
    public void A_learner_with_no_words_is_asked_for_the_first_and_not_every_day()
    {
        var plan = new Case().Plan();
        Assert.All(plan, p => Assert.Equal(NotificationSituation.FirstWord, p.Situation));
        Assert.Equal([21, 24, 27], plan.Select(p => p.Local.Day));
    }

    // ── Restraint ────────────────────────────────────────────────────────────

    [Fact]
    public void A_day_that_asks_for_nothing_gets_nothing() =>
        Assert.Empty(new Case { Owned = 5 }.Plan());

    [Fact]
    public void One_a_day_and_one_more_than_that_is_about_something_else()
    {
        var words = new List<Word> { NewWord(), Passed(1, Now.AddDays(-3)) };
        var one = new Case { Words = words }.Plan();
        Assert.Equal(one.Count, one.Select(p => p.Local.Date).Distinct().Count());

        var two = new Case
        {
            Words = words, Settings = new NotificationSettings { MaxPerDay = 2, MaxPerWeek = 21 },
            Prefer = p => Prefer(p, PreferredTime.Afternoon),
        }.Plan();
        Assert.Equal([14, 20], two.Take(2).Select(p => p.Local.Hour));
        Assert.Equal(two.Count, two.Select(p => p.DutyKey).Distinct().Count());
    }

    [Fact]
    public void The_week_has_a_ceiling_that_counts_what_was_already_sent()
    {
        var past = Enumerable.Range(1, 3)
            .Select(d => new PastNotification(NotificationType.DailyMission, $"mission:{d}", Now.AddDays(-d))).ToList();
        var plan = new Case { Words = [NewWord()], Past = past, Settings = new NotificationSettings { MaxPerWeek = 4 } }.Plan();

        var all = past.Select(p => p.At).Concat(plan.Select(p => p.At)).ToList();
        Assert.All(all, at => Assert.InRange(all.Count(x => x > at.AddDays(-7) && x <= at), 1, 4));
    }

    [Fact]
    public void A_day_that_already_had_one_gets_no_other_when_the_time_is_changed()
    {
        var plan = new Case
        {
            Words = [NewWord()], Past = [new(NotificationType.DailyMission, "mission:x", Now.AddHours(-2))],
        }.Plan();
        Assert.All(plan, p => Assert.NotEqual(21, p.Local.Day));
    }

    [Fact]
    public void Nothing_is_planned_for_the_quiet_hours()
    {
        Assert.Empty(new Case { Words = [NewWord()], Prefer = p => Prefer(p, quietFrom: 19) }.Plan());
        Assert.NotEmpty(new Case { Words = [NewWord()], Prefer = p => Prefer(p, quietFrom: 21) }.Plan());
    }

    [Theory]
    [InlineData(22, 7, 23, true)]
    [InlineData(22, 7, 3, true)]
    [InlineData(22, 7, 7, false)]
    [InlineData(22, 7, 20, false)]
    [InlineData(13, 15, 14, true)]
    [InlineData(9, 9, 9, false)]
    public void Quiet_hours_cross_midnight(int from, int until, int at, bool quiet) =>
        Assert.Equal(quiet, new QuietHours(new TimeOnly(from, 0), new TimeOnly(until, 0)).Contains(new TimeOnly(at, 0)));

    [Fact]
    public void Off_is_off_and_a_kind_switched_off_makes_room_for_the_next()
    {
        Assert.Empty(new Case { Words = [NewWord()], Prefer = p => Prefer(p, enabled: false) }.Plan());
        Assert.Empty(new Case { Words = [NewWord()], Settings = new NotificationSettings { Enabled = false } }.Plan());

        var plan = new Case { Words = [NewWord()], Prefer = p => Prefer(p, skill: false) }.Plan();
        Assert.All(plan, p => Assert.Equal(NotificationSituation.MissionWaiting, p.Situation));
    }

    [Fact]
    public void A_situation_with_no_active_sentence_is_never_chosen()
    {
        var plan = new Case { Words = [NewWord()], CanSay = s => s != NotificationSituation.SkillReady }.Plan();
        Assert.All(plan, p => Assert.Equal(NotificationSituation.MissionWaiting, p.Situation));
    }

    // ── The learner's own clock ──────────────────────────────────────────────

    [Fact]
    public void The_time_is_the_learners_own_wherever_they_are()
    {
        foreach (var (zone, utc) in new[] { ("Asia/Aden", 17), ("Europe/London", 20), ("Asia/Kuala_Lumpur", 12) })
        {
            var first = new Case { Words = [NewWord()], Zone = TimeZoneInfo.FindSystemTimeZoneById(zone) }.Plan()[0];
            Assert.Equal((20, utc), (first.Local.Hour, first.At.UtcDateTime.Hour));
        }
    }

    [Fact]
    public void A_time_already_gone_today_is_tomorrows_and_no_other_hour_stands_in()
    {
        var plan = new Case { Words = [NewWord()], Prefer = p => Prefer(p, PreferredTime.Morning) }.Plan();
        Assert.All(plan, p => Assert.Equal(8, p.Local.Hour));
        Assert.Equal(22, plan[0].Local.Day);
    }

    [Fact]
    public void Asking_again_changes_nothing()
    {
        var words = new List<Word> { NewWord(), Passed(1, Now), Passed(4, Now.AddDays(-1)) };
        var c = new Case { Words = words, Ripe = [Now.AddDays(2)] };
        Assert.Equal(c.Plan().Select(p => (p.At, p.DutyKey)), c.Plan().Select(p => (p.At, p.DutyKey)));
    }

    // ── The sentences ────────────────────────────────────────────────────────

    [Theory]
    [InlineData(1, "كلمة واحدة", "1 word")]
    [InlineData(2, "كلمتان", "2 words")]
    [InlineData(5, "5 كلمات", "5 words")]
    [InlineData(11, "11 كلمة", "11 words")]
    [InlineData(103, "103 كلمات", "103 words")]
    public void A_count_agrees_with_its_noun(int n, string arabic, string english)
    {
        var values = new NotificationValues(n, SkillType.Listening);
        Assert.Equal($"الاستماع: {arabic}", NotificationText.Render("{skill}: {words}", "ar", values));
        Assert.Equal($"Listening: {english}", NotificationText.Render("{skill}: {words}", "en", values));
    }

    [Theory]
    [InlineData("Your {skill} is ready", null)]
    [InlineData("", "Write")]
    [InlineData("{word_list}", "Not available")]
    [InlineData("{streak}", "Not available")]
    [InlineData("{skill is ready", "not closed")]
    public void A_template_is_refused_for_what_it_cannot_say(string template, string? problem)
    {
        var said = NotificationText.ProblemWith(template, NotificationSituation.SkillReady, 80);
        if (problem is null) Assert.Null(said);
        else Assert.Contains(problem, said);
    }

    [Fact]
    public void Every_situation_opens_its_own_place_and_never_the_home_screen()
    {
        foreach (var situation in Enum.GetValues<NotificationSituation>())
            Assert.Contains(situation.Info().DeepLink, (string[])["/session/{skill}", "/mission", "/weekly-review", "/weekly-film", "/add-word"]);
        Assert.Equal("/session/listening", NotificationText.RenderLink("/session/{skill}", SkillType.Listening));
    }

    [Fact]
    public void The_shipped_settings_are_valid_and_nonsense_is_not()
    {
        Assert.Empty(new NotificationSettings().Problems());
        var bad = new NotificationSettings { MaxPerDay = 0, MorningHour = 21, AttributionHours = 0 }.Problems();
        Assert.Equal(["afternoonHour", "attributionHours", "maxPerDay"], bad.Keys.Order());
    }

    // ── What happened to one ─────────────────────────────────────────────────

    [Fact]
    public void A_notification_only_moves_forward()
    {
        var campaign = NotificationCampaign.Create("x", NotificationSituation.MissionWaiting, "en", "t", "b", Now);
        NotificationLog Fresh() => NotificationLog.Schedule(User, campaign, "t", "b", "/mission", "d", Now, null, null, null, Now);
        var later = Now.AddHours(3);

        var opened = Fresh();
        Assert.True(opened.Open(later, later));
        // Reported together or late, a delivery does not undo a tap, and a
        // thing that was read did not fail.
        Assert.False(opened.Deliver(later));
        Assert.False(opened.Fail("not_fired"));
        Assert.Equal((NotificationStatus.Opened, (DateTimeOffset?)Now, (DateTimeOffset?)Now, (DateTimeOffset?)later),
            (opened.Status, opened.SentAt, opened.DeliveredAt, opened.OpenedAt));

        // A phone whose clock is a day ahead did not open it tomorrow.
        var ahead = Fresh();
        ahead.Open(later.AddDays(1), later);
        Assert.Equal(later, ahead.OpenedAt);

        var failed = Fresh();
        Assert.True(failed.Send());
        Assert.True(failed.Fail("not_fired"));
        Assert.Null(failed.SentAt);
        Assert.False(failed.Cancel());
    }
}
