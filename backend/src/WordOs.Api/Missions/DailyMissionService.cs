using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WordOs.Api.Admin;
using WordOs.Api.Endpoints;
using WordOs.Api.Notifications;
using WordOs.Application.Abstractions;
using WordOs.Application.Words;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Missions;
using WordOs.Domain.Notifications;
using WordOs.Domain.Review;
using WordOs.Domain.Sessions;
using WordOs.Domain.Words;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Missions;

/// <summary>
/// Organises a learner's day out of what already exists (ADR-145).
/// </summary>
/// <remarks>
/// <code>
/// rest day, with words added this week ─► the week's film, then its questions
/// something officially due ────────────► those duties, one card per skill
/// nothing due, but words that were hard ► up to ten of them, three ways
/// none of that ────────────────────────► free reading and listening
/// </code>
///
/// <para>Everything it offers is run by the feature that already ran it: the
/// skill sessions, the weekly review's question engine, the reading and
/// listening generator. What is here is the choosing and the bookkeeping. It
/// calls none of <c>ApplySessionResult</c>, <c>RecordExposure</c>,
/// <c>MarkReviewed</c>, <c>Archive</c> or the level engine, and it writes to no
/// table the pipeline reads.</para>
///
/// <para>Every path that changes a mission holds the learner's mission lock, so
/// the app asking, a lesson ending and an answer arriving at once settle in
/// turn rather than overwriting each other.</para>
/// </remarks>
public sealed class DailyMissionService(
    WordOsDbContext db,
    WordOsConfiguration config,
    DailyMissionSettingsStore store,
    FilmWorkshop workshop,
    NotificationAttribution notifications,
    IOptions<AdminIntelOptions> intel,
    IOptions<WeeklyFilmOptions> film,
    TimeProvider clock,
    ILogger<DailyMissionService> logger)
{
    private const string LockScope = "daily-mission";

    // ── The learner's day ────────────────────────────────────────────────────

    /// <summary>The learner's own clock, as their phone reports it.</summary>
    /// <remarks>
    /// Sent as a header on every request. A build that sends none gets the
    /// product's reporting offset, which is what "today" meant everywhere
    /// before this (ADR-052).
    /// </remarks>
    private TimeSpan Offset => TimeSpan.FromMinutes(
        RequestOrigin.Current?.UtcOffsetMinutes ?? config.ReportingUtcOffsetHours * 60);

    private DateOnly Today => DayOf(clock.GetUtcNow(), Offset);

    private static DateOnly DayOf(DateTimeOffset at, TimeSpan offset) =>
        DateOnly.FromDateTime(at.ToOffset(offset).DateTime);

    private static DateTimeOffset StartOf(DateOnly day, TimeSpan offset) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), offset).ToUniversalTime();

    public Task<IAsyncDisposable> LockAsync(Guid userId, CancellationToken ct) =>
        RowLock.AcquireAsync(db, LockScope, userId, ct);

    // ── Reading the mission ──────────────────────────────────────────────────

    public async Task<object> GetAsync(Guid userId, CancellationToken ct)
    {
        var settings = await store.GetAsync(ct);
        if (!settings.Enabled) return new { enabled = false };

        Guid? produce;
        DailyMission? mission;
        string? notice;
        await using (await LockAsync(userId, ct))
        {
            (mission, notice, produce) = await RefreshAsync(userId, settings, ct);
            await db.SaveChangesAsync(ct);
        }

        // Outside the lock and after the save: the workshop reads the row.
        if (produce is { } filmId) workshop.Start(filmId);

        return await ViewAsync(userId, mission, notice, settings, ct);
    }

    /// <summary>
    /// Finds or makes today's mission and brings it level with the records.
    /// </summary>
    private async Task<(DailyMission? Mission, string? Notice, Guid? Produce)> RefreshAsync(
        Guid userId, DailyMissionSettings settings, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var today = Today;

        await CloseEarlierAsync(userId, today, now, ct);

        var mission = await TodaysAsync(userId, ct);
        var restDay = IsRestDay(settings, today);
        var words = await DutyWordsAsync(userId, today, ct);
        var openSessions = await OpenExercisesAsync(userId, ct);
        var duties = restDay && mission?.MissionType != MissionType.CoreSkillDuties
            ? []
            : await DutiesAsync(userId, mission, words, openSessions, settings, today, now, ct);

        // ── The rest day ─────────────────────────────────────────────────────
        if (restDay && mission?.MissionType != MissionType.CoreSkillDuties)
        {
            var (weekFilm, produce) = await WeeksFilmAsync(userId, settings, today, mission, now, ct);
            if (weekFilm is not null)
            {
                if (mission is null) mission = Generate(userId, today, MissionType.WeeklyFilm, now);
                else if (mission.MissionType != MissionType.WeeklyFilm)
                    mission.BecomeKind(MissionType.WeeklyFilm, now);

                mission.AttachFilm(weekFilm.Id, weekFilm.CycleStart, weekFilm.CycleEnd);
                var watch = mission.Add(MissionItemType.Film, null, now);
                foreach (var id in await ExistingAsync(weekFilm.WordIds.Take(config.WeeklyReviewMaxWords), ct))
                    mission.Add(MissionItemType.FilmWord, id, now);
                if (weekFilm.WatchedAt is { } watched) Complete(mission, watch, watched);
                await SettleAsync(mission, now, ct);
                return (mission, null, produce);
            }
        }

        // ── Duties ───────────────────────────────────────────────────────────
        if (duties.Count > 0)
        {
            mission ??= Generate(userId, today, MissionType.CoreSkillDuties, now);
            if (mission.MissionType != MissionType.CoreSkillDuties)
                mission.BecomeKind(MissionType.CoreSkillDuties, now);

            Apply(mission, duties, now);
            await SettleAsync(mission, now, ct);
            return (mission, null, null);
        }

        if (mission is not null)
        {
            // Words deleted since are no longer part of the day.
            var alive = (await ExistingAsync(mission.Items.Select(i => i.WordId).OfType<Guid>(), ct)).ToHashSet();
            foreach (var item in mission.Items.Where(i => i.WordId is { } id && !alive.Contains(id))) item.Cancel();
            if (mission.MissionType == MissionType.CoreSkillDuties) Apply(mission, duties, now);
            await SettleAsync(mission, now, ct);

            if (mission.TotalItems > 0)
                return (mission, mission.MissionType == MissionType.SupplementalVocabularyReview
                    ? restDay ? Notices.NoWeeklyWords : Notices.NoDuties
                    : null, null);

            // Every word it was about was deleted. An empty mission is not
            // shown to anybody; the day is worked out afresh.
            db.DailyMissions.Remove(mission);
            await db.SaveChangesAsync(ct);
        }

        // ── Reinforcement ────────────────────────────────────────────────────
        var selection = settings.ReinforcementEnabled
            ? ReinforcementPolicy.Select(
                await ReinforcementEvidence.LoadAsync(db, userId, settings, now, ct), settings, now)
            : new ReinforcementSelection([], 0, 0);

        if (selection.Selected.Count == 0)
        {
            // Nothing to make a mission of, and none is invented. The learner
            // is offered the free lessons the app has always had.
            return (null, restDay ? Notices.NoWeeklyWords
                : selection.CoolingDown > 0 ? Notices.RecentlyReviewed
                : await db.Words.AnyAsync(w => w.UserId == userId, ct) ? Notices.NothingDifficult
                : Notices.NoWords, null);
        }

        mission = Generate(userId, today, MissionType.SupplementalVocabularyReview, now);
        foreach (var chosen in selection.Selected)
            mission.Add(MissionItemType.ReinforcementWord, chosen.Evidence.WordId, now,
                priority: chosen.Score, incorrectAttempts: chosen.Evidence.Incorrect);
        await SettleAsync(mission, now, ct);

        ServerEvents.Add(db, userId, AnalyticsEventNames.ReinforcementWordsSelected, now,
            props: new
            {
                missionId = mission.Id,
                words = selection.Selected.Count,
                difficult = selection.Difficult,
                // How many of the hardest words the history kept out.
                avoidedRecent = selection.CoolingDown,
            },
            eventId: AnalyticsEventId.From(AnalyticsEventNames.ReinforcementWordsSelected, mission.Id));

        return (mission, restDay ? Notices.NoWeeklyWords : Notices.NoDuties, null);
    }

    /// <summary>
    /// The rest day exists for the film. With the film off there is nothing to
    /// put in the duties' place, so they are not taken away.
    /// </summary>
    internal static bool IsRestDay(DailyMissionSettings settings, DateOnly day) =>
        settings.RestDayEnabled && settings.FilmEnabled && day.DayOfWeek == settings.RestDay;

    private Task<DailyMission?> TodaysAsync(Guid userId, CancellationToken ct)
    {
        var today = Today;
        return db.DailyMissions.Include(m => m.Items)
            .FirstOrDefaultAsync(m => m.UserId == userId && m.MissionDate == today, ct);
    }

    private DailyMission Generate(Guid userId, DateOnly day, MissionType type, DateTimeOffset now)
    {
        var mission = DailyMission.Create(userId, day, (int)Offset.TotalMinutes, type, now);
        db.DailyMissions.Add(mission);
        ServerEvents.Add(db, userId, AnalyticsEventNames.DailyMissionGenerated, now,
            props: new { missionId = mission.Id, type = type.ToWire(), date = day.ToString("yyyy-MM-dd") },
            eventId: AnalyticsEventId.From(AnalyticsEventNames.DailyMissionGenerated, mission.Id));
        return mission;
    }

    // ── Duties ───────────────────────────────────────────────────────────────

    /// <param name="DoneAt">When the pipeline judged it today, or null while it is due.</param>
    private sealed record Duty(Guid WordId, SkillType Skill, DateTimeOffset? DoneAt);

    private sealed record OpenExercise(Guid Id, SkillType Skill, bool IsPractice, Guid? MissionId, IReadOnlyList<Guid> WordIds);

    /// <summary>
    /// Words in the pipeline, and those that left it today by finishing it.
    /// </summary>
    private async Task<List<Word>> DutyWordsAsync(Guid userId, DateOnly today, CancellationToken ct)
    {
        var from = StartOf(today, Offset);
        return await db.Words.AsNoTracking()
            .Where(w => w.UserId == userId
                        && (w.State == WordState.Learning || w.Skills.Any(s => s.LastAttemptAt >= from)))
            .Include(w => w.Skills)
            .ToListAsync(ct);
    }

    private async Task<List<OpenExercise>> OpenExercisesAsync(Guid userId, CancellationToken ct) =>
        (await db.SkillSessions.AsNoTracking()
            .Where(s => s.UserId == userId && !s.IsComplete)
            .Where(s => s.ContentText != null || s.TranscriptJson != null || s.Items.Any())
            .ToListAsync(ct))
        .Select(s => new OpenExercise(s.Id, s.Skill, s.IsPractice, s.DailyMissionId, s.WordIds))
        .ToList();

    /// <summary>
    /// Today's duties: what the pipeline has judged today, and what it says is
    /// due now — up to one sitting a skill.
    /// </summary>
    /// <remarks>
    /// Whether a word is due is <see cref="Word.IsEligibleFor"/>'s answer, and
    /// whether one is done is <see cref="WordSkillState.LastAttemptAt"/>, which
    /// only an official result writes. A duty failed is still a duty done: the
    /// pipeline has rescheduled it, and it cannot be done again today.
    /// </remarks>
    private async Task<List<Duty>> DutiesAsync(
        Guid userId, DailyMission? mission, List<Word> words, List<OpenExercise> open,
        DailyMissionSettings settings, DateOnly today, DateTimeOffset now, CancellationToken ct)
    {
        var from = StartOf(today, Offset);
        var until = StartOf(today.AddDays(1), Offset);
        var levels = await db.SkillLevels.AsNoTracking().Where(l => l.UserId == userId)
            .ToDictionaryAsync(l => l.Skill, ct);
        var duties = new List<Duty>();

        foreach (var skill in config.SkillsOrder)
        {
            var judged = words
                .Select(w => (w.Id, At: w.Skills.FirstOrDefault(s => s.Skill == skill)?.LastAttemptAt))
                .Where(x => x.At >= from && x.At < until)
                .ToList();
            duties.AddRange(judged.Select(x => new Duty(x.Id, skill, x.At)));

            // The exercise already open first, then what today already listed,
            // then the pipeline's own order — so the list on the card is the
            // list the lesson opens, and it does not reshuffle as it is worked.
            var inHand = open.Where(o => o.Skill == skill && !o.IsPractice).SelectMany(o => o.WordIds).ToHashSet();
            var listed = mission?.Items
                .Where(i => i.ItemType == MissionItemType.SkillDuty && i.Skill == skill
                            && i.Status == MissionItemStatus.Pending)
                .Select(i => i.WordId!.Value).ToHashSet() ?? [];
            var room = settings.CapDutiesAtDailyTarget
                ? Math.Max(listed.Count, SkillDuties.SittingSize(levels, skill, config) - judged.Count)
                : int.MaxValue;

            duties.AddRange(SkillDuties.Due(words, skill, now)
                .OrderByDescending(w => inHand.Contains(w.Id))
                .ThenByDescending(w => listed.Contains(w.Id))
                .Take(room)
                .Select(w => new Duty(w.Id, skill, null)));
        }

        return duties;
    }

    private void Apply(DailyMission mission, List<Duty> duties, DateTimeOffset now)
    {
        // Done first: a word judged today and due again at once (the Owner
        // brought its schedule forward) has had its turn.
        foreach (var duty in duties.OrderBy(d => d.DoneAt is null))
        {
            var item = mission.Add(MissionItemType.SkillDuty, duty.WordId, now, duty.Skill);
            if (duty.DoneAt is { } at) Complete(mission, item, at);
        }

        var current = duties.Select(d => (d.WordId, d.Skill)).ToHashSet();
        foreach (var gone in mission.Items.Where(i => i.ItemType == MissionItemType.SkillDuty
                                                      && !current.Contains((i.WordId!.Value, i.Skill!.Value))))
            gone.Cancel();
    }

    // ── The week's film ──────────────────────────────────────────────────────

    /// <summary>
    /// This week's film, claimed if the week has words and none exists yet.
    /// </summary>
    /// <returns>No film when the week has no words; and the id to make, if one should be.</returns>
    private async Task<(WeeklyFilm? Film, Guid? Produce)> WeeksFilmAsync(
        Guid userId, DailyMissionSettings settings, DateOnly today, DailyMission? mission,
        DateTimeOffset now, CancellationToken ct)
    {
        if (!settings.FilmEnabled) return (null, null);

        var week = LearningWeek.Containing(today, settings.WeekStartsOn);
        var existing = await db.WeeklyFilms.FirstOrDefaultAsync(
            f => f.UserId == userId && f.CycleStart == week.Start, ct);

        if (existing is not null)
        {
            // Still "being made" long after it should have been: the process
            // that was making it is gone.
            if (existing.Status == FilmStatus.Generating
                && now - existing.AttemptedAt > TimeSpan.FromMinutes(film.Value.StallMinutes))
            {
                if (existing.Attempts >= settings.FilmMaxAttempts) existing.Fail(0);
                else
                {
                    existing.Retry(now);
                    return (existing, existing.Id);
                }
            }
            return (existing, null);
        }

        // A reinforcement already begun today is not taken away.
        if (mission?.StartedAt is not null) return (null, null);

        var words = await WeeksWordsAsync(userId, week, ct);
        if (words.Count < settings.FilmMinWords) return (null, null);

        var level = await db.SkillLevels
            .Where(l => l.UserId == userId && l.UserSelectedLevel != null)
            .OrderByDescending(l => l.Skill == SkillType.Listening)
            .Select(l => l.UserSelectedLevel).FirstOrDefaultAsync(ct) ?? CefrLevel.B1;

        var claimed = WeeklyFilm.Claim(userId, week, words, level, now);
        db.WeeklyFilms.Add(claimed);
        return (claimed, settings.FilmAutoGenerate ? claimed.Id : null);
    }

    /// <summary>Every word added in the learning week, oldest first.</summary>
    private async Task<List<Guid>> WeeksWordsAsync(Guid userId, LearningWeek week, CancellationToken ct)
    {
        var from = StartOf(week.Start, Offset);

        // Words added on the last rest day, after that week's film was made,
        // were in no film. They belong to this one.
        var last = await db.WeeklyFilms.AsNoTracking()
            .Where(f => f.UserId == userId && f.CycleStart == week.Start.AddDays(-7))
            .Select(f => (DateTimeOffset?)f.WordsCutoffAt).FirstOrDefaultAsync(ct);
        if (last < from) from = last.Value;

        return await db.Words
            .Where(w => w.UserId == userId && w.AddedAt >= from)
            .OrderBy(w => w.AddedAt).Select(w => w.Id).ToListAsync(ct);
    }

    /// <summary>Makes the film, or tries again after a failure, because the learner asked.</summary>
    public async Task<IResult> RequestFilmAsync(Guid userId, CancellationToken ct)
    {
        var settings = await store.GetAsync(ct);
        var now = clock.GetUtcNow();
        WeeklyFilm? weekFilm;
        var start = false;

        await using (await LockAsync(userId, ct))
        {
            (_, weekFilm) = await TodaysFilmAsync(userId, ct);
            if (weekFilm is null) return NoFilm();

            if (weekFilm.Status == FilmStatus.Failed && weekFilm.Attempts < settings.FilmMaxAttempts)
            {
                weekFilm.Retry(now);
                start = true;
            }
            // Claimed and waiting to be asked for (automatic generation is off).
            else if (weekFilm.Status == FilmStatus.Generating && !settings.FilmAutoGenerate) start = true;

            await db.SaveChangesAsync(ct);
        }

        if (start) workshop.Start(weekFilm.Id);
        return Results.Ok(new { status = weekFilm.Status.ToWire() });
    }

    private async Task<(DailyMission? Mission, WeeklyFilm? Film)> TodaysFilmAsync(Guid userId, CancellationToken ct)
    {
        var mission = await TodaysAsync(userId, ct);
        return mission is { MissionType: MissionType.WeeklyFilm, FilmId: { } id }
            ? (mission, await db.WeeklyFilms.FirstOrDefaultAsync(f => f.Id == id, ct))
            : (mission, null);
    }

    private static IResult NoFilm() =>
        Problems.Conflict("NO_FILM_TODAY", "There is no film in today's mission.");

    public async Task<IResult> FilmAsync(Guid userId, CancellationToken ct)
    {
        var (_, weekFilm) = await TodaysFilmAsync(userId, ct);
        if (weekFilm is null) return NoFilm();
        if (weekFilm.Status != FilmStatus.Ready)
            return Problems.Conflict("FILM_NOT_READY", "This week's film is not ready yet.");

        var words = await db.Words.AsNoTracking().Where(w => weekFilm.WordIds.Contains(w.Id)).ToListAsync(ct);
        return Results.Ok(FilmContent.ToResponse(weekFilm, words));
    }

    /// <summary>The film was opened, or watched to its end.</summary>
    public async Task<IResult> FilmProgressAsync(Guid userId, bool watched, CancellationToken ct)
    {
        var settings = await store.GetAsync(ct);
        await using (await LockAsync(userId, ct))
        {
            var (mission, weekFilm) = await TodaysFilmAsync(userId, ct);
            if (mission is null || weekFilm is null) return NoFilm();
            if (weekFilm.Status != FilmStatus.Ready)
                return Problems.Conflict("FILM_NOT_READY", "This week's film is not ready yet.");

            var now = clock.GetUtcNow();
            Begin(mission, now);

            if (weekFilm.Open(now))
            {
                ServerEvents.Add(db, userId, AnalyticsEventNames.WeeklyFilmViewed, now,
                    props: new { missionId = mission.Id, filmId = weekFilm.Id },
                    eventId: AnalyticsEventId.From(AnalyticsEventNames.WeeklyFilmViewed, weekFilm.Id));
                await PresentAsync(mission, weekFilm.UsedWordIds, ReinforcementSource.WeeklyFilm, null, settings, now, ct);
            }
            // Watching it is the activity a film's notification asks for (ADR-147).
            if (weekFilm.WatchedAt is null)
                await notifications.StartedAsync(userId, weekFilm.Id, NotificationActivity.Film, null, weekFilm.OpenedAt!.Value, ct);

            if (watched && weekFilm.Watch(now))
            {
                ServerEvents.Add(db, userId, AnalyticsEventNames.WeeklyFilmCompleted, now,
                    durationMs: (int)Math.Min(int.MaxValue, (now - weekFilm.OpenedAt!.Value).TotalMilliseconds),
                    props: new { missionId = mission.Id, filmId = weekFilm.Id },
                    eventId: AnalyticsEventId.From(AnalyticsEventNames.WeeklyFilmCompleted, weekFilm.Id));
                Complete(mission, mission.Add(MissionItemType.Film, null, now), now);
                await SettleAsync(mission, now, ct);
                await notifications.CompletedAsync(weekFilm.Id, ct);
            }

            await db.SaveChangesAsync(ct);
        }
        return Results.NoContent();
    }

    /// <summary>The questions after the film, asked by the weekly review's own engine.</summary>
    public async Task<IResult> StartFilmReviewAsync(Guid userId, CancellationToken ct)
    {
        await using var held = await LockAsync(userId, ct);
        var (mission, weekFilm) = await TodaysFilmAsync(userId, ct);
        if (mission is null || weekFilm is null) return NoFilm();
        if (!ReviewIsOpen(weekFilm))
            return Problems.Conflict("FILM_NOT_WATCHED", "Watch the film first; the questions are about it.");

        if (await OpenReviewAsync(mission, ReviewPurpose.Film, ct) is { } unfinished)
        {
            await PickedUpAsync(unfinished, ct);
            return Results.Ok(WeeklyReviewEndpoints.ToStartResponse(unfinished));
        }

        var ids = mission.Items.Where(i => i.ItemType == MissionItemType.FilmWord).Select(i => i.WordId!.Value).ToList();
        var words = await db.Words.Where(w => ids.Contains(w.Id)).OrderBy(w => w.AddedAt).ToListAsync(ct);
        var others = await OtherWordsAsync(userId, ids, ct);
        var questions = FilmQuestions.Build(
            weekFilm, words, others, (await store.GetAsync(ct)).FilmStoryQuestions, Random.Shared);

        return await BeginReviewAsync(mission, ReviewPurpose.Film, questions, words.Count,
            AnalyticsEventNames.WeeklyFilmReviewStarted, ct);
    }

    /// <summary>
    /// After the film — or without it, when it could not be made: a rest day
    /// with words in it always has something to do.
    /// </summary>
    private static bool ReviewIsOpen(WeeklyFilm f) => f.WatchedAt is not null || f.Status == FilmStatus.Failed;

    // ── Reinforcement ────────────────────────────────────────────────────────

    public async Task<IResult> StartReinforcementAsync(
        Guid userId, ReinforcementMode mode, IAiContentService ai, CancellationToken ct)
    {
        var settings = await store.GetAsync(ct);
        if (!settings.Modes.Contains(mode))
            return Problems.Conflict("MODE_UNAVAILABLE", "That way of reviewing is not available.");

        Guid missionId;
        List<Word> words;
        await using (await LockAsync(userId, ct))
        {
            var mission = await TodaysAsync(userId, ct);
            if (mission is not { MissionType: MissionType.SupplementalVocabularyReview })
                return Problems.Conflict("NO_REINFORCEMENT_TODAY", "Today's mission is not a vocabulary review.");

            words = await MissionWordsAsync(mission, ct);
            if (words.Count == 0)
                return Problems.Conflict("NO_REINFORCEMENT_TODAY", "None of today's words are left to review.");

            missionId = mission.Id;

            if (mode == ReinforcementMode.MultipleChoice)
            {
                if (await OpenReviewAsync(mission, ReviewPurpose.Reinforcement, ct) is { } unfinished)
                {
                    await PickedUpAsync(unfinished, ct);
                    return Results.Ok(ReinforcementResponse(mode, WeeklyReviewEndpoints.ToStartResponse(unfinished), null));
                }

                Choose(mission, mode);
                var random = Random.Shared;
                var meanings = words.Select(w => w.Meaning)
                    .Concat((await OtherWordsAsync(userId, words.Select(w => w.Id).ToList(), ct)).Select(w => w.Meaning))
                    .ToList();
                var started = await BeginReviewAsync(mission, ReviewPurpose.Reinforcement,
                    WeeklyReviewEndpoints.Shuffled(words, random)
                        .Select(w => WeeklyReviewEndpoints.MeaningQuestion(w, meanings, random)).ToList(),
                    words.Count, AnalyticsEventNames.SupplementalReviewStarted, ct,
                    payload => ReinforcementResponse(mode, payload, null));
                return started;
            }
        }

        // The passage takes seconds to write, so no lock is held for it. The
        // session itself is claimed before anything is spent (ADR-063).
        var skill = mode == ReinforcementMode.Reading ? SkillType.Reading : SkillType.Listening;
        var lesson = await SessionEndpoints.StartSessionAsync(
            userId, skill, true, new SessionEndpoints.Reinforcement(missionId, words),
            db, ai, config, intel, clock, ct);
        if (lesson.Error is not null) return lesson.Error;

        await using (await LockAsync(userId, ct))
        {
            var mission = await db.DailyMissions.Include(m => m.Items).FirstAsync(m => m.Id == missionId, ct);
            Choose(mission, mode);
            await notifications.StartedAsync(lesson.Session!, ct);

            // Shown, because the text in the learner's hands contains it —
            // read here, never taken from what the model says it used (R2).
            await PresentAsync(mission,
                ActiveWordReuseDetector.Detect(lesson.Session!.ContentText, words, w => w.Text).Select(w => w.Id),
                SourceOf(mode), mode, settings, clock.GetUtcNow(), ct);
            await db.SaveChangesAsync(ct);
        }

        return Results.Ok(ReinforcementResponse(mode, null, lesson.Payload));
    }

    private static object ReinforcementResponse(ReinforcementMode mode, object? review, object? session) =>
        new { mode = mode.ToWire(), review, session };

    private static ReinforcementSource SourceOf(ReinforcementMode mode) => mode switch
    {
        ReinforcementMode.Reading => ReinforcementSource.Reading,
        ReinforcementMode.Listening => ReinforcementSource.Listening,
        _ => ReinforcementSource.SupplementalReview,
    };

    private void Choose(DailyMission mission, ReinforcementMode mode)
    {
        var now = clock.GetUtcNow();
        Begin(mission, now);
        if (mission.ReinforcementMode != mode)
            ServerEvents.Add(db, mission.UserId, AnalyticsEventNames.ReinforcementOptionSelected, now,
                props: new { missionId = mission.Id, mode = mode.ToWire(), first = mission.ReinforcementMode is null });
        mission.Choose(mode, now);
    }

    /// <summary>The mission's words, hardest first — the same ones for every mode.</summary>
    private async Task<List<Word>> MissionWordsAsync(DailyMission mission, CancellationToken ct)
    {
        var order = mission.Items.Where(i => i.ItemType == MissionItemType.ReinforcementWord)
            .OrderBy(i => i.Position).Select(i => i.WordId!.Value).ToList();
        var words = await db.Words.Where(w => order.Contains(w.Id)).ToListAsync(ct);
        return words.OrderBy(w => order.IndexOf(w.Id)).ToList();
    }

    /// <summary>A few of the learner's other words, to make wrong options from.</summary>
    private Task<List<Word>> OtherWordsAsync(Guid userId, List<Guid> except, CancellationToken ct) =>
        except.Count >= 4
            ? Task.FromResult(new List<Word>())
            : db.Words.AsNoTracking().Where(w => w.UserId == userId && !except.Contains(w.Id))
                .OrderByDescending(w => w.AddedAt).Take(12).ToListAsync(ct);

    // ── Reviews that belong to a mission ─────────────────────────────────────

    private Task<WeeklyReview?> OpenReviewAsync(DailyMission mission, ReviewPurpose purpose, CancellationToken ct) =>
        db.WeeklyReviews.Include(r => r.Items)
            .FirstOrDefaultAsync(r => r.DailyMissionId == mission.Id && r.Purpose == purpose && !r.IsComplete, ct);

    /// <summary>A round left open and come back to may have been a notification's doing.</summary>
    private async Task PickedUpAsync(WeeklyReview review, CancellationToken ct)
    {
        await notifications.StartedAsync(review, ct);
        await db.SaveChangesAsync(ct);
    }

    private async Task<IResult> BeginReviewAsync(
        DailyMission mission, ReviewPurpose purpose, IReadOnlyList<WeeklyReviewItem> questions, int words,
        string startedEvent, CancellationToken ct, Func<object, object>? wrap = null)
    {
        var now = clock.GetUtcNow();
        Begin(mission, now);

        var review = WeeklyReview.StartForMission(
            mission.UserId, purpose, mission.Id, StartOf(mission.WeeklyCycleStart ?? mission.MissionDate, Offset), now);
        foreach (var q in questions) review.AddItem(q);
        db.WeeklyReviews.Add(review);
        await notifications.StartedAsync(review, ct);
        db.SupplementalReviewSessions.Add(
            SupplementalReviewSession.Start(mission.UserId, mission.Id, review.Id, words, now));

        ServerEvents.Add(db, mission.UserId, startedEvent, now, sessionId: review.Id,
            props: new { missionId = mission.Id, questions = questions.Count, words },
            eventId: AnalyticsEventId.From(startedEvent, review.Id));
        await db.SaveChangesAsync(ct);

        var payload = WeeklyReviewEndpoints.ToStartResponse(review);
        return Results.Ok(wrap is null ? payload : wrap(payload));
    }

    /// <summary>
    /// Records an answer in a mission's review, in the answer's own transaction.
    /// </summary>
    /// <remarks>
    /// Called by the review endpoint before it saves, under the mission lock.
    /// The item has already been marked by the engine.
    /// </remarks>
    public async Task RecordAnswerAsync(
        WeeklyReview review, WeeklyReviewItem item, string answer, bool correct, int? elapsedMs, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var settings = await store.GetAsync(ct);
        var mission = await db.DailyMissions.Include(m => m.Items)
            .FirstOrDefaultAsync(m => m.Id == review.DailyMissionId, ct);
        var session = await db.SupplementalReviewSessions.FirstOrDefaultAsync(s => s.ReviewId == review.Id, ct);
        if (mission is null || session is null) return;

        var first = item.Attempts == 1;
        var source = review.Purpose == ReviewPurpose.Film
            ? ReinforcementSource.WeeklyFilm : ReinforcementSource.SupplementalReview;
        ReinforcementMode? mode = review.Purpose == ReviewPurpose.Film ? null : ReinforcementMode.MultipleChoice;

        ServerEvents.Add(db, review.UserId, AnalyticsEventNames.SupplementalReviewItemAnswered, now,
            sessionId: review.Id, wordId: item.WordId, attempt: item.Attempts, passed: correct, durationMs: elapsedMs,
            props: new { missionId = mission.Id, source = source.ToWire(), question = item.Kind.ToWire() },
            eventId: AnalyticsEventId.From(
                AnalyticsEventNames.SupplementalReviewItemAnswered, review.Id, item.Id, item.Attempts));

        if (item.WordId is not { } wordId) return;
        if (first) session.RecordFirstAnswer(correct);

        var missionItem = mission.Items.FirstOrDefault(i => i.WordId == wordId && i.ItemType is not MissionItemType.SkillDuty);
        var state = await db.Words.Where(w => w.Id == wordId).Select(w => (WordState?)w.State).FirstOrDefaultAsync(ct);
        if (state is null) return; // Deleted since the question was written.

        db.SupplementalReviewItems.Add(SupplementalReviewItem.Record(
            session.Id, wordId, state.Value, missionItem?.PriorityScore, answer, correct, item.Attempts, now));

        await PresentAsync(mission, [wordId], source, mode, settings, now, ct);
        if (first) await ReviewedAsync(mission, [wordId], source, correct, settings, now, ct);

        if (item.IsCleared && missionItem is not null)
        {
            missionItem.Restore();
            Complete(mission, missionItem, now);
            await SettleAsync(mission, now, ct);
        }
    }

    /// <summary>Records that a mission's review was finished, in its own transaction.</summary>
    public async Task RecordReviewCompletedAsync(WeeklyReview review, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var session = await db.SupplementalReviewSessions.FirstOrDefaultAsync(s => s.ReviewId == review.Id, ct);
        var mission = await db.DailyMissions.Include(m => m.Items)
            .FirstOrDefaultAsync(m => m.Id == review.DailyMissionId, ct);
        if (session is null || mission is null || !session.Complete(now)) return;

        var isFilm = review.Purpose == ReviewPurpose.Film;
        var name = isFilm ? AnalyticsEventNames.WeeklyFilmReviewCompleted : AnalyticsEventNames.SupplementalReviewCompleted;
        ServerEvents.Add(db, review.UserId, name, now, sessionId: review.Id,
            durationMs: (int)Math.Min(int.MaxValue, (now - session.StartedAt).TotalMilliseconds),
            props: new
            {
                missionId = mission.Id, words = session.TotalWords,
                correct = session.CorrectAnswers, accuracy = session.AccuracyPercentage,
            },
            eventId: AnalyticsEventId.From(name, review.Id));

        await FinishedAsync(mission, isFilm ? ReinforcementSource.WeeklyFilm : ReinforcementSource.SupplementalReview,
            isFilm ? null : ReinforcementMode.MultipleChoice, now, ct);
        await SettleAsync(mission, now, ct);
    }

    // ── Reacting to lessons ──────────────────────────────────────────────────

    /// <summary>An official exercise was opened: today's mission has begun.</summary>
    public Task SkillStartedAsync(Guid userId, CancellationToken ct) => QuietlyAsync(userId, async () =>
    {
        if (await TodaysAsync(userId, ct) is { MissionType: MissionType.CoreSkillDuties } mission)
            Begin(mission, clock.GetUtcNow());
        return null;
    }, ct);

    /// <summary>A lesson ended. Reads what it recorded; asks the learner for nothing.</summary>
    public Task SessionCompletedAsync(SkillSession session, CancellationToken ct) => QuietlyAsync(session.UserId, async () =>
    {
        var settings = await store.GetAsync(ct);
        var now = clock.GetUtcNow();

        if (session.DailyMissionId is { } missionId)
        {
            var mission = await db.DailyMissions.Include(m => m.Items).FirstOrDefaultAsync(m => m.Id == missionId, ct);
            if (mission is null) return null;

            var mode = session.Skill == SkillType.Reading ? ReinforcementMode.Reading : ReinforcementMode.Listening;
            var met = await db.WordReinforcements
                .Where(h => h.DailyMissionId == missionId && h.SourceType == SourceOf(mode))
                .Select(h => h.WordId).ToListAsync(ct);

            await ReviewedAsync(mission, met, SourceOf(mode), null, settings, now, ct);
            await FinishedAsync(mission, SourceOf(mode), mode, now, ct);

            foreach (var item in mission.Items.Where(i => i.ItemType == MissionItemType.ReinforcementWord))
            {
                if (met.Contains(item.WordId!.Value))
                {
                    item.Restore();
                    Complete(mission, item, now);
                }
                // The text did not use it, so the learner did not meet it. It
                // leaves today rather than standing between them and the end of
                // it, and — never having been shown — can be chosen again
                // tomorrow. A text that used none of them finishes nothing.
                else if (met.Count > 0) item.Cancel();
            }
            await SettleAsync(mission, now, ct);
            return null;
        }

        if (session.IsPractice || !settings.Enabled || await TodaysAsync(session.UserId, ct) is null) return null;
        return (await RefreshAsync(session.UserId, settings, ct)).Produce;
    }, ct);

    /// <summary>
    /// Runs bookkeeping that must never fail a lesson. Whatever it misses, the
    /// next time the mission is read it is worked out from the records again.
    /// </summary>
    private async Task QuietlyAsync(Guid userId, Func<Task<Guid?>> work, CancellationToken ct)
    {
        try
        {
            Guid? produce;
            await using (await LockAsync(userId, ct))
            {
                produce = await work();
                await db.SaveChangesAsync(ct);
            }
            if (produce is { } filmId) workshop.Start(filmId);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            db.ChangeTracker.Clear();
            logger.LogError(e, "Daily mission: could not record a lesson; the next read will.");
        }
    }

    // ── Small shared steps ───────────────────────────────────────────────────

    private void Begin(DailyMission mission, DateTimeOffset now)
    {
        if (!mission.Start(now)) return;
        ServerEvents.Add(db, mission.UserId, AnalyticsEventNames.DailyMissionStarted, now,
            props: new { missionId = mission.Id, type = mission.MissionType.ToWire() },
            eventId: AnalyticsEventId.From(AnalyticsEventNames.DailyMissionStarted, mission.Id));
    }

    private void Complete(DailyMission mission, DailyMissionItem item, DateTimeOffset at)
    {
        if (!item.Complete(at)) return;
        Begin(mission, at);
        ServerEvents.Add(db, mission.UserId, AnalyticsEventNames.DailyMissionItemCompleted, at,
            wordId: item.WordId, skill: item.Skill,
            props: new { missionId = mission.Id, item = item.ItemType.ToWire() },
            eventId: AnalyticsEventId.From(AnalyticsEventNames.DailyMissionItemCompleted, item.Id));
    }

    private async Task SettleAsync(DailyMission mission, DateTimeOffset now, CancellationToken ct)
    {
        if (!mission.Recount(now)) return;

        // Once a day, however often more became due and was finished again.
        await ServerEvents.AddOnceAsync(db, mission.UserId, AnalyticsEventNames.DailyMissionCompleted, mission.Id, now, ct,
            durationMs: (int)Math.Min(int.MaxValue, (now - mission.StartedAt!.Value).TotalMilliseconds),
            props: new { missionId = mission.Id, type = mission.MissionType.ToWire(), items = mission.TotalItems });
    }

    private async Task PresentAsync(
        DailyMission mission, IEnumerable<Guid> wordIds, ReinforcementSource source, ReinforcementMode? mode,
        DailyMissionSettings settings, DateTimeOffset now, CancellationToken ct)
    {
        var ids = (await ExistingAsync(wordIds, ct)).ToList();
        if (ids.Count == 0) return;

        var before = await db.WordReinforcements
            .Where(h => h.UserId == mission.UserId && ids.Contains(h.WordId))
            .Select(h => new { h.WordId, h.DailyMissionId, h.SourceType, h.ReviewCount }).ToListAsync(ct);

        foreach (var id in ids)
        {
            if (before.Any(h => h.WordId == id && h.DailyMissionId == mission.Id && h.SourceType == source)) continue;
            db.WordReinforcements.Add(WordReinforcement.Present(
                mission.UserId, id, mission.Id, source, mode, mission.CreatedAt,
                before.Where(h => h.WordId == id).Select(h => h.ReviewCount).DefaultIfEmpty(0).Max(),
                settings.ReviewCooldownDays, now));
            ServerEvents.Add(db, mission.UserId, AnalyticsEventNames.ReinforcementWordPresented, now, wordId: id,
                props: new { missionId = mission.Id, source = source.ToWire(), mode = mode?.ToWire() },
                eventId: AnalyticsEventId.From(
                    AnalyticsEventNames.ReinforcementWordPresented, mission.Id, id, source));
        }
    }

    private async Task ReviewedAsync(
        DailyMission mission, IReadOnlyCollection<Guid> wordIds, ReinforcementSource source, bool? correct,
        DailyMissionSettings settings, DateTimeOffset now, CancellationToken ct)
    {
        foreach (var row in await HistoryAsync(mission, source, ct))
        {
            if (!wordIds.Contains(row.WordId) || row.ReviewedAt is not null) continue;
            row.Review(correct, settings.ReviewCooldownDays, now);
            ServerEvents.Add(db, mission.UserId, AnalyticsEventNames.ReinforcementWordReviewed, now,
                wordId: row.WordId, passed: correct,
                props: new { missionId = mission.Id, source = source.ToWire() },
                eventId: AnalyticsEventId.From(
                    AnalyticsEventNames.ReinforcementWordReviewed, mission.Id, row.WordId, source));
        }
    }

    private async Task FinishedAsync(
        DailyMission mission, ReinforcementSource source, ReinforcementMode? mode, DateTimeOffset now, CancellationToken ct)
    {
        var rows = (await HistoryAsync(mission, source, ct)).Where(h => h.ReviewedAt is not null).ToList();
        foreach (var row in rows) row.Complete(now);
        if (mode is null) return;

        await ServerEvents.AddOnceAsync(db, mission.UserId, AnalyticsEventNames.ReinforcementCompleted,
            $"{mission.Id}:{source}", now, ct,
            props: new { missionId = mission.Id, mode = mode.Value.ToWire(), words = rows.Count });
    }

    private async Task<List<WordReinforcement>> HistoryAsync(
        DailyMission mission, ReinforcementSource source, CancellationToken ct)
    {
        await db.WordReinforcements
            .Where(h => h.DailyMissionId == mission.Id && h.SourceType == source).LoadAsync(ct);
        // The change tracker, so rows added earlier in this unit count too.
        return db.WordReinforcements.Local
            .Where(h => h.DailyMissionId == mission.Id && h.SourceType == source).ToList();
    }

    /// <summary>Those of these words the learner still has, in the order given.</summary>
    private async Task<IReadOnlyList<Guid>> ExistingAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var wanted = ids.Distinct().ToList();
        if (wanted.Count == 0) return [];
        var alive = (await db.Words.Where(w => wanted.Contains(w.Id)).Select(w => w.Id).ToListAsync(ct)).ToHashSet();
        return wanted.Where(alive.Contains).ToList();
    }

    /// <summary>Earlier days are over: finished, left unfinished, or never begun.</summary>
    private async Task CloseEarlierAsync(Guid userId, DateOnly today, DateTimeOffset now, CancellationToken ct)
    {
        var earlier = await db.DailyMissions.Include(m => m.Items)
            .Where(m => m.UserId == userId && m.MissionDate < today
                        && (m.Status == MissionStatus.Pending || m.Status == MissionStatus.InProgress))
            .ToListAsync(ct);

        foreach (var mission in earlier)
        {
            if (!mission.Close(now)) continue;
            ServerEvents.Add(db, userId, AnalyticsEventNames.DailyMissionAbandoned, now,
                props: new
                {
                    missionId = mission.Id, type = mission.MissionType.ToWire(),
                    done = mission.CompletedItems, items = mission.TotalItems,
                },
                eventId: AnalyticsEventId.From(AnalyticsEventNames.DailyMissionAbandoned, mission.Id));
        }

        var rounds = await (
            from s in db.SupplementalReviewSessions
            join m in db.DailyMissions on s.DailyMissionId equals m.Id
            where s.UserId == userId && s.Status == SupplementalReviewStatus.InProgress && m.MissionDate < today
            select s).ToListAsync(ct);
        foreach (var round in rounds.Where(r => r.Abandon()))
            ServerEvents.Add(db, userId, AnalyticsEventNames.SupplementalReviewAbandoned, now, sessionId: round.ReviewId,
                props: new
                {
                    missionId = round.DailyMissionId,
                    answered = round.CorrectAnswers + round.IncorrectAnswers, words = round.TotalWords,
                },
                eventId: AnalyticsEventId.From(AnalyticsEventNames.SupplementalReviewAbandoned, round.ReviewId));
    }

    // ── What the app draws ───────────────────────────────────────────────────

    /// <summary>Why today looks the way it does. Keys: the app says them (ADR-035).</summary>
    private static class Notices
    {
        public const string NoDuties = "NO_DUTIES";
        public const string NoWeeklyWords = "NO_WEEKLY_WORDS";
        public const string RecentlyReviewed = "RECENTLY_REVIEWED";
        public const string NothingDifficult = "NOTHING_DIFFICULT";
        public const string NoWords = "NO_WORDS";
    }

    /// <summary>The kind of day with no mission in it.</summary>
    private const string FreePractice = "FREE_PRACTICE";

    private async Task<object> ViewAsync(
        Guid userId, DailyMission? mission, string? notice, DailyMissionSettings settings, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var today = Today;
        var kind = mission?.MissionType;
        var ids = mission?.Counted.Select(i => i.WordId).OfType<Guid>().Distinct().ToList() ?? [];
        if (kind == MissionType.SupplementalVocabularyReview)
            ids = ids.Union(mission!.Items.Select(i => i.WordId).OfType<Guid>()).ToList();
        var words = (await db.Words.AsNoTracking().Where(w => ids.Contains(w.Id)).ToListAsync(ct))
            .ToDictionary(w => w.Id);
        var open = await OpenExercisesAsync(userId, ct);

        object Word(DailyMissionItem i) => new
        {
            wordId = i.WordId,
            text = words[i.WordId!.Value].Text,
            meaning = words[i.WordId!.Value].Meaning,
            state = words[i.WordId!.Value].State.ToWire(),
            completed = i.Status == MissionItemStatus.Completed,
            incorrectAttempts = i.IncorrectAttempts,
        };
        bool Known(DailyMissionItem i) => i.WordId is { } id && words.ContainsKey(id);

        object[] skills = [];
        object? recommended = null;
        if (kind == MissionType.CoreSkillDuties)
        {
            var due = await DutyWordsAsync(userId, today, ct);
            var cards = config.SkillsOrder.Select(skill =>
            {
                var items = mission!.Counted.Where(i => i.Skill == skill && Known(i))
                    .OrderBy(i => i.Position).ToList();
                var done = items.Count(i => i.Status == MissionItemStatus.Completed);
                return (Skill: skill, Items: items, Done: done, Left: items.Count - done,
                    Waiting: Math.Max(0, SkillDuties.Due(due, skill, now).Count - (items.Count - done)),
                    Session: open.FirstOrDefault(o => o.Skill == skill && !o.IsPractice)?.Id);
            }).Where(c => c.Items.Count > 0).ToList();

            skills = cards.Select(c => (object)new
            {
                skill = c.Skill.ToWire(),
                status = c.Left == 0 ? "COMPLETED" : c.Session is not null || c.Done > 0 ? "IN_PROGRESS" : "AVAILABLE",
                total = c.Items.Count,
                completed = c.Done,
                remaining = c.Left,
                // Due, and beyond one sitting: shown, so nobody thinks the
                // rest were lost, and not asked for today.
                waitingAfterThis = c.Waiting,
                activeSessionId = c.Session,
                words = c.Items.Select(Word).ToList(),
            }).ToArray();

            // What they were in the middle of, or the first thing the pipeline
            // would have them do. A suggestion: every card starts.
            var next = cards.Where(c => c.Left > 0).OrderByDescending(c => c.Session is not null).ToList();
            if (next.Count > 0)
                recommended = new { skill = next[0].Skill.ToWire(), wordCount = next[0].Left };
        }

        object? reinforcement = null;
        if (kind == MissionType.SupplementalVocabularyReview)
        {
            var rounds = await db.SupplementalReviewSessions.AsNoTracking()
                .Where(s => s.DailyMissionId == mission!.Id).ToListAsync(ct);
            var history = await db.WordReinforcements.AsNoTracking()
                .Where(h => h.DailyMissionId == mission!.Id)
                .Select(h => new { h.SourceType, h.Status }).ToListAsync(ct);
            reinforcement = new
            {
                selectedMode = mission!.ReinforcementMode?.ToWire(),
                words = mission.Items.Where(i => i.ItemType == MissionItemType.ReinforcementWord && Known(i))
                    .OrderBy(i => i.Position).Select(Word).ToList(),
                modes = settings.Modes.Distinct().Select(mode =>
                {
                    var skill = mode == ReinforcementMode.Reading ? SkillType.Reading : SkillType.Listening;
                    var sessions = open.Where(o => o.Skill == skill).ToList();
                    var finished = mode == ReinforcementMode.MultipleChoice
                        ? rounds.Any(r => r.Status == SupplementalReviewStatus.Completed)
                        : history.Any(h => h.SourceType == SourceOf(mode) && h.Status == ReinforcementStatus.Completed);
                    var begun = mode == ReinforcementMode.MultipleChoice
                        ? rounds.Any(r => r.Status == SupplementalReviewStatus.InProgress)
                        : sessions.Any(o => o.MissionId == mission.Id);
                    return new
                    {
                        mode = mode.ToWire(),
                        status = begun ? "IN_PROGRESS" : finished ? "COMPLETED" : "AVAILABLE",
                        // An official exercise left open at this skill holds it.
                        available = mode == ReinforcementMode.MultipleChoice || sessions.All(o => o.IsPractice),
                        accuracy = mode == ReinforcementMode.MultipleChoice
                            ? rounds.Where(r => r.Status == SupplementalReviewStatus.Completed)
                                .OrderByDescending(r => r.CompletedAt).Select(r => (double?)r.AccuracyPercentage).FirstOrDefault()
                            : null,
                    };
                }).ToList(),
            };
        }

        object? filmView = null;
        if (kind == MissionType.WeeklyFilm && mission!.FilmId is { } filmId
            && await db.WeeklyFilms.AsNoTracking().Where(f => f.Id == filmId)
                .Select(f => new
                {
                    f.Status, f.Title, f.OpenedAt, f.WatchedAt, f.Attempts, f.UsedWordIds, f.CycleStart, f.CycleEnd,
                }).FirstOrDefaultAsync(ct) is { } f)
        {
            var rounds = await db.SupplementalReviewSessions.AsNoTracking()
                .Where(s => s.DailyMissionId == mission.Id).ToListAsync(ct);
            var finished = rounds.Where(r => r.Status == SupplementalReviewStatus.Completed)
                .OrderByDescending(r => r.CompletedAt).FirstOrDefault();
            filmView = new
            {
                status = f.Status.ToWire(),
                title = f.Title,
                cycleStart = f.CycleStart,
                cycleEnd = f.CycleEnd,
                opened = f.OpenedAt is not null,
                watched = f.WatchedAt is not null,
                canRetry = f.Status == FilmStatus.Failed && f.Attempts < settings.FilmMaxAttempts,
                wordsInFilm = f.UsedWordIds.Count,
                words = mission.Counted.Where(i => i.ItemType == MissionItemType.FilmWord && Known(i))
                    .OrderBy(i => i.Position).Select(Word).ToList(),
                reviewStatus = rounds.Any(r => r.Status == SupplementalReviewStatus.InProgress) ? "IN_PROGRESS"
                    : finished is not null ? "COMPLETED"
                    : f.WatchedAt is not null || f.Status == FilmStatus.Failed ? "AVAILABLE"
                    : "LOCKED",
                reviewAccuracy = finished?.AccuracyPercentage,
            };
        }

        return new
        {
            enabled = true,
            missionId = mission?.Id,
            date = today,
            kind = kind?.ToWire() ?? FreePractice,
            status = mission?.Status.ToWire(),
            isRestDay = IsRestDay(settings, today),
            notice,
            progress = new
            {
                total = mission?.TotalItems ?? 0,
                completed = mission?.CompletedItems ?? 0,
                remaining = (mission?.TotalItems ?? 0) - (mission?.CompletedItems ?? 0),
                percentage = mission?.CompletionPercentage ?? 0,
            },
            recommended,
            skills,
            reinforcement,
            film = filmView,
            // Always there, whatever kind of day it is: the two lessons that
            // need no words (Part 2 §5). Never a duty and never counted.
            freePractice = new[] { SkillType.Reading.ToWire(), SkillType.Listening.ToWire() },
        };
    }
}
