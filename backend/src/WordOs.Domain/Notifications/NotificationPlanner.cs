using WordOs.Domain.Common;
using WordOs.Domain.Missions;
using WordOs.Domain.Words;

namespace WordOs.Domain.Notifications;

/// <summary>A notification already given: its type, its duty, and when it was for.</summary>
public sealed record PastNotification(NotificationType Type, string DutyKey, DateTimeOffset At);

/// <summary>Today's mission as it stands.</summary>
public sealed record MissionToday(Guid Id, MissionType Type, MissionStatus Status, int Remaining);

/// <param name="CycleKey">The learning week, as one short name.</param>
public sealed record FilmDay(string CycleKey, Guid? WordId);

/// <summary>What the planner has to go on. It asks the database for nothing.</summary>
/// <param name="Learning">Words in the pipeline, with their skill states.</param>
/// <param name="OwnedWords">Every word the learner has, in any state.</param>
/// <param name="JudgedToday">Skills already practised today.</param>
/// <param name="SittingSize">
/// The most words one lesson at a skill takes for this learner (ADR-126).
/// </param>
/// <param name="RipeAt">For each word still owed a weekly review, when it ripens.</param>
/// <param name="ReviewedToday">Whether a weekly review was finished today.</param>
/// <param name="MissionsEnabled">Whether learners have a Daily Mission at all.</param>
/// <param name="DifficultAt">Words worth going over on a day with nothing due.</param>
/// <param name="FilmOn">The film of this local day, when it is one with a film still to watch.</param>
public sealed record PlannerFacts(
    IReadOnlyList<Word> Learning,
    int OwnedWords,
    IReadOnlySet<SkillType> JudgedToday,
    Func<SkillType, int> SittingSize,
    IReadOnlyList<DateTimeOffset> RipeAt,
    bool ReviewedToday,
    bool MissionsEnabled,
    MissionToday? Mission,
    Func<DateTimeOffset, IReadOnlyList<(Guid Id, string Text)>> DifficultAt,
    Func<DateOnly, FilmDay?> FilmOn);

public sealed record PlannedNotification(
    DateTimeOffset At, DateTime Local, NotificationSituation Situation, string DutyKey,
    NotificationValues Values, Guid? WordId, Guid? MissionId);

/// <summary>
/// Decides which notifications one learner gets in the coming days (ADR-147).
/// </summary>
/// <remarks>
/// <para>Pure and deterministic: the same facts plan the same days, so asking
/// again changes nothing on the phone.</para>
///
/// <para><b>What each slot may say is what will be true when it fires.</b> The
/// phone shows these with no network and nobody to ask (ADR-090), so a day is
/// planned from what the pipeline already knows about it: which words will be
/// due, which will have ripened. What only today can know — a mission begun or
/// finished, a skill practised — is used for today alone, and the plan is made
/// again after every lesson.</para>
///
/// <para><b>One duty is announced once.</b> Every candidate carries a key that
/// names its duty, and a key already used is not used again. "Listening is
/// ready" returns when another word becomes ready there, not because the same
/// two are still waiting; for those there is the mission's own reminder.</para>
///
/// <para>A day with nothing to do gets nothing. The reminders before this
/// spoke twice a day whatever was true, and a notification that asks for
/// nothing is how a learner learns not to read the next one.</para>
/// </remarks>
public static class NotificationPlanner
{
    public static IReadOnlyList<PlannedNotification> Plan(
        PlannerFacts facts, NotificationPreferences preferences, NotificationSettings settings,
        WordOsConfiguration config, TimeZoneInfo zone, IReadOnlyList<PastNotification> past,
        Func<NotificationSituation, bool> canSay, DateTimeOffset now)
    {
        if (!settings.Enabled || !preferences.NotificationsEnabled) return [];

        var given = past.ToList();
        var used = past.Select(p => p.DutyKey).ToHashSet();
        var planned = new List<PlannedNotification>();
        var today = DayIn(now, zone);

        for (var i = 0; i < settings.HorizonDays; i++)
        {
            var day = today.AddDays(i);
            foreach (var hour in HoursOf(preferences.PreferredTime, settings))
            {
                var local = day.ToDateTime(new TimeOnly(hour, 0));
                if (preferences.Quiet.Contains(TimeOnly.FromDateTime(local))) continue;
                // An hour the clocks skip that night. Nobody is told anything
                // at a time that does not exist; the hour after it does.
                if (zone.IsInvalidTime(local)) local = local.AddHours(1);
                var at = new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
                if (at <= now) continue;

                if (given.Count(p => DayIn(p.At, zone) == day) >= settings.MaxPerDay) continue;
                if (given.Count(p => p.At > at.AddDays(-7) && p.At <= at) >= settings.MaxPerWeek) continue;

                var next = Candidates(facts, config, at, day, today).FirstOrDefault(c =>
                    !used.Contains(c.DutyKey)
                    && preferences.Allows(c.Situation.Info().Type)
                    && canSay(c.Situation)
                    && !TooSoon(c.Situation.Info().Type, day, given, settings, zone));
                if (next is null) continue;

                planned.Add(next with { At = at, Local = local });
                used.Add(next.DutyKey);
                given.Add(new PastNotification(next.Situation.Info().Type, next.DutyKey, at));
            }
        }

        return planned;
    }

    public static DateOnly DayIn(DateTimeOffset at, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);

    /// <summary>The chosen time — and the ones after it only when a day may hold more than one.</summary>
    /// <remarks>
    /// Somebody who asked for the morning and opens the app at ten is told
    /// nothing at two: they did not choose the afternoon.
    /// </remarks>
    private static IEnumerable<int> HoursOf(PreferredTime preferred, NotificationSettings settings) =>
        Enum.GetValues<PreferredTime>().Where(t => t >= preferred).Take(settings.MaxPerDay).Select(settings.HourOf);

    private static bool TooSoon(
        NotificationType type, DateOnly day, List<PastNotification> given, NotificationSettings settings, TimeZoneInfo zone)
    {
        var every = type switch
        {
            NotificationType.VocabularyReview => settings.ReviewEveryDays,
            NotificationType.Progress => settings.ProgressEveryDays,
            _ => 1,
        };
        return every > 1 && given.Any(p => p.Type == type && day.DayNumber - DayIn(p.At, zone).DayNumber < every);
    }

    /// <summary>Everything true at this moment that asks for something, most useful first.</summary>
    private static IEnumerable<PlannedNotification> Candidates(
        PlannerFacts facts, WordOsConfiguration config, DateTimeOffset at, DateOnly day, DateOnly today)
    {
        PlannedNotification Of(
            NotificationSituation situation, string duty, NotificationValues? values = null, Guid? word = null,
            Guid? mission = null) =>
            new(at, default, situation, duty, values ?? new NotificationValues(), word, mission);

        var isToday = day == today;
        var mission = isToday ? facts.Mission : null;

        if (facts.OwnedWords == 0)
        {
            yield return Of(NotificationSituation.FirstWord, $"first-word:{day:yyyyMMdd}");
            yield break;
        }

        // The day is done. Whatever is still waiting was left out of today on
        // purpose, and the reward for finishing is to be left alone.
        if (mission?.Status == MissionStatus.Completed) yield break;

        // ── The film ─────────────────────────────────────────────────────────
        if (facts.MissionsEnabled && facts.FilmOn(day) is { } film)
            yield return Of(NotificationSituation.WeeklyFilm, $"film:{film.CycleKey}", word: film.WordId, mission: mission?.Id);

        // ── A mission left half-way ──────────────────────────────────────────
        if (facts.MissionsEnabled && mission is { Status: MissionStatus.InProgress, Remaining: > 0 })
            yield return Of(NotificationSituation.MissionUnfinished, $"mission:{day:yyyyMMdd}",
                new NotificationValues(mission.Remaining), mission: mission.Id);

        // ── A skill with something new in it ─────────────────────────────────
        var due = config.SkillsOrder
            .Where(skill => !(isToday && facts.JudgedToday.Contains(skill)))
            .Select(skill => (Skill: skill, Words: SkillDuties.Due(facts.Learning, skill, at)))
            .Where(d => d.Words.Count > 0)
            .ToList();

        foreach (var (skill, words) in due.OrderByDescending(d => d.Words.Count)
                     .ThenBy(d => config.PipelinePosition(d.Skill)))
        {
            // Named by the last word to become ready there, so the name changes
            // exactly when there is something new to say.
            //
            // The count is one lesson's, which is what the hub says and what a
            // tap opens. The whole backlog is a reason to postpone (ADR-090).
            var newest = words[^1];
            var readyAt = newest.SkillState(skill).AvailableAt ?? newest.AddedAt;
            yield return Of(NotificationSituation.SkillReady,
                $"skill:{skill.ToWire()}:{readyAt.UtcDateTime:yyyyMMddHHmm}",
                new NotificationValues(Math.Min(words.Count, facts.SittingSize(skill)), skill), newest.Id, mission?.Id);
        }

        // ── The weekly challenge ─────────────────────────────────────────────
        if (!(isToday && facts.ReviewedToday) && facts.RipeAt.Any(r => r <= at))
            yield return Of(NotificationSituation.ReviewChallenge, $"review:{day:yyyyMMdd}");

        // ── One lesson from Active ───────────────────────────────────────────
        var last = config.SkillsOrder[^1];
        if (due.FirstOrDefault(d => d.Skill == last).Words is { Count: > 0 } closing)
            yield return Of(NotificationSituation.AlmostActive, $"progress:{day:yyyyMMdd}",
                new NotificationValues(Math.Min(closing.Count, facts.SittingSize(last)), last), closing[0].Id, mission?.Id);

        if (!facts.MissionsEnabled) yield break;

        // ── Nothing due, and words that were hard ────────────────────────────
        var difficult = due.Count == 0 ? facts.DifficultAt(at) : [];
        if (difficult.Count > 0)
            yield return Of(NotificationSituation.ReviewDifficult, $"review:{day:yyyyMMdd}",
                new NotificationValues(difficult.Count, WordList: difficult.Take(3).Select(w => w.Text).ToList()),
                difficult[0].Id, mission?.Id);

        // ── The mission itself ───────────────────────────────────────────────
        if (mission is not null || due.Count > 0 || difficult.Count > 0)
            yield return Of(NotificationSituation.MissionWaiting, $"mission:{day:yyyyMMdd}", mission: mission?.Id);
    }
}
