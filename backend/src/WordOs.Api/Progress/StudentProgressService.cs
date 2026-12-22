using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using WordOs.Api.Admin;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Progress;
using WordOs.Domain.Review;
using WordOs.Domain.Sessions;
using WordOs.Domain.Words;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Progress;

/// <summary>Everything the progress page judges by (rule R3). Section <c>StudentProgress</c>.</summary>
public sealed class StudentProgressOptions
{
    public const string SectionName = "StudentProgress";

    /// <summary>
    /// Learning days a week for a learner who has not chosen. Four is what the
    /// two-day gaps between skills give a learner who keeps up with them.
    /// </summary>
    public int DefaultWeeklyGoalDays { get; init; } = 4;

    /// <summary>Weeks drawn on the trend charts, this one included.</summary>
    public int TrendWeeks { get; init; } = 8;

    /// <summary>Fewest first answers before an accuracy is shown: a week's, or a skill's in all.</summary>
    public int MinimumAnswers { get; init; } = 10;

    /// <summary>Fewest words judged at a skill before its success rate is shown, or a week of it drawn.</summary>
    public int MinimumDecisions { get; init; } = 3;

    /// <summary>Fewest activities in the same part of last week before two weeks are compared.</summary>
    public int MinimumActivities { get; init; } = 2;

    /// <summary>Hours into a week before it is compared with the last.</summary>
    public int MinimumHoursIntoWeek { get; init; } = 48;

    /// <summary>An accuracy that moved by no more than this has not moved.</summary>
    public double FlatAccuracy { get; init; } = 0.03;

    // Null rather than a default list: configuration adds to a list it finds,
    // and a setting that can only lengthen the ladder is not a setting.
    public int[]? ActiveWordSteps { get; init; }
    public int[]? StreakSteps { get; init; }
    public int[]? ActivitySteps { get; init; }

    /// <summary>Minutes an idle learner's history is kept in memory.</summary>
    public int CacheMinutes { get; init; } = 20;

    /// <summary>Most rows of history kept in memory, over every learner.</summary>
    public int CacheRows { get; init; } = 200_000;

    public IReadOnlyList<int> ActiveWordLadder => ActiveWordSteps ?? [1, 10, 25, 50, 100, 250, 500];
    public IReadOnlyList<int> StreakLadder => StreakSteps ?? [3, 7, 14, 30, 60, 100];
    public IReadOnlyList<int> ActivityLadder => ActivitySteps ?? [1, 10, 50, 100, 250, 500];
}

/// <summary>One learner's history as the page needs it, and the stamp it was read at.</summary>
public sealed record ProgressHistory(
    ProgressHistory.Stamp ReadAt,
    IReadOnlyList<ProgressHistory.Exercise> Exercises,
    IReadOnlyList<ProgressHistory.Finished> Activities,
    IReadOnlyList<ProgressHistory.Decision> Decisions,
    IReadOnlyList<ProgressHistory.Activation> Activations,
    IReadOnlyList<ProgressHistory.Time> LearningTimes)
{
    /// <summary>Changes whenever anything the history is made of does.</summary>
    /// <remarks>
    /// Every answer, judgement, completion and screen time writes an event, and
    /// the log is never edited, so its length and its last row name a moment.
    /// Both are needed: ids are handed out before a change is saved, so a lower
    /// one can appear after a higher. Deleting a word writes no event and is
    /// counted beside them.
    /// </remarks>
    public readonly record struct Stamp(int Events, long LastEvent, int DeletedWords);

    /// <summary>One exercise's answers. Practice included, as the admin area counts them.</summary>
    public readonly record struct Exercise(SkillType Skill, DateTimeOffset StartedAt, AnswerFigures Answers);

    /// <param name="Counted">An official exercise or weekly review; false for practice and the film.</param>
    public readonly record struct Finished(DateTimeOffset At, bool Counted);

    public readonly record struct Decision(SkillType Skill, bool Passed, DateTimeOffset At);

    public readonly record struct Activation(DateTimeOffset At, bool Deleted);

    public readonly record struct Time(DateTimeOffset StartedAt, double Ms);

    public int Rows => 1 + Exercises.Count + Activities.Count + Decisions.Count + Activations.Count + LearningTimes.Count;
}

/// <summary>Histories already read, so that opening the page again reads only what may have changed.</summary>
/// <remarks>
/// In this process's memory and safe to lose: a restart costs one read per
/// learner. With several instances each keeps its own, and none can be stale,
/// because the stamp is asked of the database every time.
/// </remarks>
public sealed class ProgressCache(IOptions<StudentProgressOptions> options) : IDisposable
{
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = options.Value.CacheRows });

    public ProgressHistory? Find(Guid userId, ProgressHistory.Stamp stamp) =>
        _cache.Get<ProgressHistory>(userId) is { } known && known.ReadAt == stamp ? known : null;

    public void Keep(Guid userId, ProgressHistory history) =>
        _cache.Set(userId, history, new MemoryCacheEntryOptions
        {
            Size = history.Rows,
            SlidingExpiration = TimeSpan.FromMinutes(options.Value.CacheMinutes),
        });

    public void Dispose() => _cache.Dispose();
}

/// <summary>
/// The learner's own progress (ADR-148).
/// </summary>
/// <remarks>
/// <para>Two halves. What can change without the learner doing anything (which
/// words are due) is read each time, and is one small query over their words.
/// What they have done is read once and kept until they do more.</para>
///
/// <para>No definition of its own: what is due is <see cref="Word.IsEligibleFor"/>,
/// accuracy is <see cref="AnswerFigures"/>, time is <see cref="LearningTime"/>, and
/// the week and the day are the admin area's. It reads and never writes to a
/// word.</para>
/// </remarks>
public sealed class StudentProgressService(
    WordOsDbContext db,
    WordOsConfiguration config,
    IOptions<StudentProgressOptions> options,
    IOptions<AdminIntelOptions> intel,
    ProgressCache cache,
    TimeProvider clock)
{
    public const string Accuracy = "ACCURACY";
    public const string LearningDays = "LEARNING_DAYS";
    public const string SkillsCompleted = "SKILLS_COMPLETED";
    public const string WordsActivated = "WORDS_ACTIVATED";

    private StudentProgressOptions Options => options.Value;

    public async Task<StudentProgress?> ReadAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new { u.CreatedAt, u.WeeklyGoalDays }).FirstOrDefaultAsync(ct);
        if (user is null) return null;

        var now = clock.GetUtcNow();
        var today = config.ReportingDay(now);
        var weekDay = IntelDataset.WeekOf(today);
        var week = new Span(config.StartOf(weekDay), config.StartOf(weekDay.AddDays(7)));

        // ── What the words are doing now ─────────────────────────────────────
        // Deleted words are out of every count here: the query filter hides
        // them, as it does in the hub and in My Words.
        var weekStart = week.From;
        var states = await db.Words.AsNoTracking().Where(w => w.UserId == userId)
            .GroupBy(w => w.State)
            .Select(g => new { State = g.Key, Count = g.Count(), ThisWeek = g.Count(w => w.AddedAt >= weekStart) })
            .ToListAsync(ct);
        var learning = await db.Words.AsNoTracking()
            .Where(w => w.UserId == userId && w.State == WordState.Learning)
            .Include(w => w.Skills).ToListAsync(ct);
        var passedBySkill = await db.Words.AsNoTracking().Where(w => w.UserId == userId)
            .SelectMany(w => w.Skills).Where(s => s.Status == SkillStatus.Passed)
            .GroupBy(s => s.Skill).Select(g => new { Skill = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Skill, x => x.Count, ct);

        int InState(WordState state) => states.FirstOrDefault(s => s.State == state)?.Count ?? 0;
        var added = states.Sum(s => s.Count);

        var history = await HistoryAsync(userId, ct);

        // ── The five skills ──────────────────────────────────────────────────
        var skills = config.SkillsOrder.Select(skill =>
        {
            var here = learning.Where(w => w.CurrentSkill == skill).ToList();
            var ready = here.Count(w => w.IsEligibleFor(skill, now));
            var done = passedBySkill.GetValueOrDefault(skill);
            var answers = Sum(history.Exercises.Where(e => e.Skill == skill));
            var judged = Judge(history.Decisions.Where(d => d.Skill == skill));
            return new SkillProgress(
                skill.ToWire(),
                Eligible: done + here.Count, Completed: done, Pending: here.Count,
                ReadyNow: ready, OpensLater: here.Count - ready,
                NotReached: Math.Max(0, added - done - here.Count),
                NextOpensAt: here.Where(w => !w.IsEligibleFor(skill, now)).Min(w => w.SkillState(skill).AvailableAt),
                Questions: answers.Questions, Answers: answers.Attempts, WordsJudged: judged.Decided,
                FirstAttemptAccuracy: Round(answers.FirstAttemptAccuracy),
                OverallAccuracy: Round(answers.OverallAccuracy),
                SuccessRate: Round(judged.PassRate),
                RetryRate: Round(answers.RetryRate),
                AccuracyReady: answers.FirstKnown >= Options.MinimumAnswers,
                SuccessReady: judged.Decided >= Options.MinimumDecisions);
        }).ToList();

        var awaiting = skills.Sum(s => s.ReadyNow);
        var active = InState(WordState.Active);
        var archived = InState(WordState.Archived);

        // ── This week, day by day ────────────────────────────────────────────
        var days = history.Activities.Select(a => config.ReportingDay(a.At)).ToHashSet();
        // Time nobody measured is unknown, and not no time at all.
        static double? Minutes(IEnumerable<ProgressHistory.Time> times, int sessions) =>
            times.Sum(t => t.Ms) is > 0 and var ms ? Math.Round(ms / 60_000, 1) : sessions == 0 ? 0 : null;
        var sessionsThisWeek = history.Activities.Count(a => a.Counted && week.Has(a.At));
        var sessions = history.Activities.Count(a => a.Counted);
        var chart = Enumerable.Range(0, 7).Select(weekDay.AddDays).Select(day =>
        {
            var finished = history.Activities.Where(a => config.ReportingDay(a.At) == day).ToList();
            return new DayProgress(
                Date(day), Today: day == today, Future: day > today, Learned: finished.Count > 0,
                Sessions: finished.Count(a => a.Counted), Practice: finished.Count(a => !a.Counted));
        }).ToList();
        var learningDays = chart.Count(d => d.Learned);
        var target = user.WeeklyGoalDays ?? Math.Clamp(Options.DefaultWeeklyGoalDays, 1, 7);

        var streak = LearningStreak.Of(days, today);

        return new StudentProgress(
            GeneratedAt: now,
            Today: Date(today),
            Vocabulary: new(added, InState(WordState.Learning), active, archived, awaiting,
                NextReadyAt: awaiting > 0 ? null : skills.Min(s => s.NextOpensAt)),
            Skills: skills,
            Week: new(
                From: Date(weekDay), To: Date(weekDay.AddDays(6)),
                LearningDays: learningDays,
                Sessions: sessionsThisWeek,
                Practice: history.Activities.Count(a => !a.Counted && week.Has(a.At)),
                SkillsCompleted: history.Decisions.Count(d => d.Passed && week.Has(d.At)),
                WordsAdded: states.Sum(s => s.ThisWeek),
                WordsActivated: history.Activations.Count(a => !a.Deleted && week.Has(a.At)),
                LearningMinutes: Minutes(history.LearningTimes.Where(t => week.Has(t.StartedAt)), sessionsThisWeek),
                Days: chart),
            Totals: new(
                Sessions: sessions,
                LearningDays: days.Count,
                LearningMinutes: Minutes(history.LearningTimes, sessions)),
            Consistency: new(streak.Current, streak.Longest, streak.LearnedToday,
                learningDays, target, GoalChosen: user.WeeklyGoalDays is not null, GoalMet: learningDays >= target),
            Journey: Journey(added, active, archived, skills),
            Comparison: Compare(history, week, now, user.CreatedAt),
            Trends: Trends(history, weekDay, config.ReportingDay(user.CreatedAt)),
            Badges:
            [
                // Out of the history, deleted words included, so that no badge
                // is ever taken back.
                Milestone.Of("ACTIVE_WORDS", history.Activations.Count, Options.ActiveWordLadder),
                Milestone.Of("STREAK", streak.Longest, Options.StreakLadder),
                Milestone.Of("ACTIVITIES", sessions, Options.ActivityLadder),
                Milestone.Of("ALL_SKILLS",
                    config.SkillsOrder.Count(s => history.Decisions.Any(d => d.Skill == s && d.Passed)),
                    [config.SkillsOrder.Count]),
            ]);
    }

    /// <summary>
    /// The path a word takes, and how many of the learner's words are where.
    /// </summary>
    /// <remarks>
    /// The first two stages always hold every word: WordOS saves no word
    /// without its meaning, so nothing can be waiting between them
    /// (<c>docs/13-LEARNING-FUNNEL.md</c> §2). They are shown because they are
    /// steps the learner takes, not because anything can be stuck there.
    /// </remarks>
    private static List<JourneyStage> Journey(
        int added, int active, int archived, IReadOnlyList<SkillProgress> skills) =>
    [
        new("NEW_WORD", null, Passed: added, Here: 0),
        new("MEANING_SELECTED", null, Passed: added, Here: 0),
        .. skills.Select(s => new JourneyStage("SKILL", s.Skill, s.Completed, s.Pending)),
        // A word outgrown and archived was Active first; it is no longer here.
        new("ACTIVE", null, Passed: active + archived, Here: active),
    ];

    /// <summary>This week so far against last week up to the same moment.</summary>
    private List<WeekComparison> Compare(ProgressHistory h, Span week, DateTimeOffset now, DateTimeOffset joined)
    {
        var sevenDays = TimeSpan.FromDays(7);
        var current = new Span(week.From, now);
        var previous = new Span(week.From - sevenDays, now - sevenDays);

        NotEnoughReason? blocked =
            now - week.From < TimeSpan.FromHours(Options.MinimumHoursIntoWeek) ? NotEnoughReason.WeekJustStarted
            : joined > previous.From ? NotEnoughReason.NoPreviousWeek
            : h.Activities.Count(a => previous.Has(a.At)) < Options.MinimumActivities ? NotEnoughReason.PreviousWeekQuiet
            : null;

        AnswerFigures Answers(Span s) => Sum(h.Exercises.Where(e => s.Has(e.StartedAt)));
        int Days(Span s) => h.Activities.Where(a => s.Has(a.At)).Select(a => config.ReportingDay(a.At)).Distinct().Count();
        WeekComparison Count(string metric, Func<Span, int> of) =>
            WeekComparison.Between(metric, of(current), of(previous), flat: 0, blocked);

        var (mine, before) = (Answers(current), Answers(previous));
        var few = mine.FirstKnown < Options.MinimumAnswers || before.FirstKnown < Options.MinimumAnswers;
        return
        [
            WeekComparison.Between(Accuracy,
                Round(mine.FirstAttemptAccuracy) ?? 0, Round(before.FirstAttemptAccuracy) ?? 0, Options.FlatAccuracy,
                blocked ?? (few ? NotEnoughReason.FewAnswers : null)),
            Count(LearningDays, Days),
            Count(SkillsCompleted, s => h.Decisions.Count(d => d.Passed && s.Has(d.At))),
            Count(WordsActivated, s => h.Activations.Count(a => !a.Deleted && s.Has(a.At))),
        ];
    }

    private ProgressTrends Trends(ProgressHistory h, DateOnly thisWeek, DateOnly joined)
    {
        var first = thisWeek.AddDays(-7 * (Math.Max(1, Options.TrendWeeks) - 1));
        // No empty weeks from before there was a learner.
        if (IntelDataset.WeekOf(joined) is var start && start > first) first = start;

        var weeks = new List<WeekPoint>();
        for (var day = first; day <= thisWeek; day = day.AddDays(7))
        {
            var span = new Span(config.StartOf(day), config.StartOf(day.AddDays(7)));
            var answers = Sum(h.Exercises.Where(e => span.Has(e.StartedAt)));
            weeks.Add(new WeekPoint(
                Date(day), Current: day == thisWeek,
                LearningDays: h.Activities.Where(a => span.Has(a.At)).Select(a => config.ReportingDay(a.At)).Distinct().Count(),
                WordsActivated: h.Activations.Count(a => !a.Deleted && span.Has(a.At)),
                Answers: answers.FirstKnown,
                Accuracy: answers.FirstKnown < Options.MinimumAnswers ? null : Round(answers.FirstAttemptAccuracy),
                Skills: config.SkillsOrder.Select(skill =>
                {
                    var judged = Judge(h.Decisions.Where(d => d.Skill == skill && span.Has(d.At)));
                    return new SkillPoint(skill.ToWire(), judged.Decided,
                        judged.Decided < Options.MinimumDecisions ? null : Round(judged.PassRate));
                }).ToList()));
        }

        // A line needs two ends. A count is known for every week there was.
        return new ProgressTrends(weeks,
            AccuracyReady: weeks.Count(w => w.Accuracy is not null) >= 2,
            CountsReady: weeks.Count >= 2 && weeks.Any(w => w.LearningDays > 0),
            SkillsReady: config.SkillsOrder.Select(s => s.ToWire()).Where(s =>
                weeks.Count(w => w.Skills.Any(p => p.Skill == s && p.SuccessRate is not null)) >= 2).ToList());
    }

    // ── Reading the history ──────────────────────────────────────────────────

    private static readonly string[] StampedEvents =
    [
        AnalyticsEventNames.SkillAttemptSubmitted, AnalyticsEventNames.SkillPassed, AnalyticsEventNames.SkillFailed,
        AnalyticsEventNames.WordActivated, AnalyticsEventNames.LearningSessionStarted,
        AnalyticsEventNames.LearningSessionEnded, AnalyticsEventNames.WeeklyFilmCompleted, AnalyticsEventNames.ScreenLeft,
    ];

    private async Task<ProgressHistory> HistoryAsync(Guid userId, CancellationToken ct)
    {
        var events = await db.AnalyticsEvents.AsNoTracking()
            .Where(e => e.UserId == userId && StampedEvents.Contains(e.Name))
            .GroupBy(e => 1).Select(g => new { Count = g.Count(), Last = g.Max(e => e.Id) })
            .SingleOrDefaultAsync(ct);
        var deleted = await db.Words.IgnoreQueryFilters()
            .CountAsync(w => w.UserId == userId && w.State == WordState.Deleted, ct);
        // Asked before the history is read: something saved in between makes
        // the stamp old and the next opening reads again, never the reverse.
        var stamp = new ProgressHistory.Stamp(events?.Count ?? 0, events?.Last ?? 0, deleted);
        if (cache.Find(userId, stamp) is { } known) return known;

        var history = await LoadAsync(userId, stamp, ct);
        cache.Keep(userId, history);
        return history;
    }

    private async Task<ProgressHistory> LoadAsync(Guid userId, ProgressHistory.Stamp stamp, CancellationToken ct)
    {
        // The session log says which exercises something was answered in, and
        // which were practice. One learner's, and only the four names.
        var log = await db.AnalyticsEvents.AsNoTracking()
            .Where(e => e.UserId == userId && e.SessionId != null
                        && (e.Name == AnalyticsEventNames.LearningSessionStarted
                            || e.Name == AnalyticsEventNames.LearningSessionEnded
                            || e.Name == AnalyticsEventNames.ScreenLeft))
            .ToListAsync(ct);
        var started = log.Where(e => e.Name == AnalyticsEventNames.LearningSessionStarted)
            .DistinctBy(e => e.SessionId).ToDictionary(e => e.SessionId!.Value);

        // Never the passages or the transcripts: only when, and whether.
        var sessions = await db.SkillSessions.AsNoTracking().Where(s => s.UserId == userId)
            .Select(s => new { s.Id, s.Skill, s.StartedAt, s.CompletedAt, s.IsComplete, s.IsPractice })
            .ToDictionaryAsync(s => s.Id, ct);
        var reviews = await db.WeeklyReviews.AsNoTracking().Where(r => r.UserId == userId)
            .Select(r => new { r.Id, r.StartedAt, r.CompletedAt, r.IsComplete, r.Purpose })
            .ToDictionaryAsync(r => r.Id, ct);
        var films = await db.WeeklyFilms.AsNoTracking()
            .Where(f => f.UserId == userId && f.WatchedAt != null)
            .Select(f => f.WatchedAt!.Value).ToListAsync(ct);

        var answered = db.SkillSessions.Where(s => s.UserId == userId).SelectMany(s => s.Items).Where(i => i.Attempts > 0);
        var figures = await answered.GroupBy(i => i.SessionId).Select(g => new
        {
            SessionId = g.Key,
            Questions = g.Count(),
            Attempts = g.Sum(i => i.Attempts),
            FirstKnown = g.Count(i => i.FirstAttemptCorrect != null),
            FirstRight = g.Count(i => i.FirstAttemptCorrect == true),
            Retried = g.Count(i => i.Attempts > 1),
        }).ToListAsync(ct);
        var right = await answered.Where(AnswerFigures.EndedRight(config.MaxAttemptsPerItem))
            .GroupBy(i => i.SessionId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        // Deleted words included: the work was done, and the admin area counts
        // it. Whether a word is still the learner's matters only for how many
        // Active words they are told they have.
        var words = db.Words.IgnoreQueryFilters().AsNoTracking().Where(w => w.UserId == userId);
        var decisions = await words.SelectMany(w => w.Events)
            .Where(e => (e.Type == WordEventType.SkillPassed || e.Type == WordEventType.SkillFailed) && e.Skill != null)
            .Select(e => new { e.Type, e.Skill, e.CreatedAt }).ToListAsync(ct);
        var activations = await words.Where(w => w.ActivatedAt != null)
            .Select(w => new { w.ActivatedAt, w.State }).ToListAsync(ct);

        var activities = sessions.Values
            .Where(s => s.IsComplete && s.CompletedAt is not null && started.ContainsKey(s.Id))
            .Select(s => new ProgressHistory.Finished(s.CompletedAt!.Value, !s.IsPractice))
            .Concat(reviews.Values
                .Where(r => r.IsComplete && r.CompletedAt is not null && started.ContainsKey(r.Id))
                .Select(r => new ProgressHistory.Finished(r.CompletedAt!.Value, r.Purpose == ReviewPurpose.Weekly)))
            .Concat(films.Select(at => new ProgressHistory.Finished(at, false)))
            .ToList();

        var screens = log.Where(e => e.Name == AnalyticsEventNames.ScreenLeft).ToLookup(e => e.SessionId!.Value);
        var measured = log.Where(e => e.Name == AnalyticsEventNames.LearningSessionEnded)
            .DistinctBy(e => e.SessionId).ToDictionary(e => e.SessionId!.Value, e => e.DurationMs);
        var official = started.Values.Where(e => IntelMetrics.Prop<bool?>(e, "practice") != true).ToList();

        // Builds before ADR-143 let the lesson's clock run in the background,
        // and only the whole event log can say for how long. Read for a learner
        // who has any such lesson, and for nobody else.
        AppUsage? usage = null;
        if (official.SelectMany(e => screens[e.SessionId!.Value]).Any(e => !LearningTime.CountsForegroundOnly(e)))
        {
            var all = await db.AnalyticsEvents.AsNoTracking().Where(e => e.UserId == userId).ToListAsync(ct);
            foreach (var e in all) e.UseCanonicalName();
            usage = AppUsage.Of(all, TimeSpan.FromMinutes(intel.Value.SessionTimeoutMinutes));
        }

        var times = official.Select(e =>
            {
                var id = e.SessionId!.Value;
                var (from, to) = sessions.TryGetValue(id, out var s) ? (s.StartedAt, s.CompletedAt)
                    : reviews.TryGetValue(id, out var r) ? (r.StartedAt, r.CompletedAt)
                    : ((DateTimeOffset?)null, (DateTimeOffset?)null);
                return (e.OccurredAt, Ms: LearningTime.Of(
                    screens[id].Sum(x => LearningTime.ScreenMs(x, () => usage ?? AppUsage.None)),
                    measured.GetValueOrDefault(id), from, to,
                    TimeSpan.FromMinutes(intel.Value.SessionCapMinutes)));
            })
            .Where(x => x.Ms is not null)
            .Select(x => new ProgressHistory.Time(x.OccurredAt, x.Ms!.Value)).ToList();

        return new ProgressHistory(stamp,
            figures.Select(f => new ProgressHistory.Exercise(sessions[f.SessionId].Skill, sessions[f.SessionId].StartedAt,
                new AnswerFigures(f.Questions, f.Attempts, f.FirstKnown, f.FirstRight, f.Retried,
                    right.GetValueOrDefault(f.SessionId)))).ToList(),
            activities,
            decisions.Select(e => new ProgressHistory.Decision(e.Skill!.Value, e.Type == WordEventType.SkillPassed, e.CreatedAt)).ToList(),
            activations.Select(w => new ProgressHistory.Activation(w.ActivatedAt!.Value, w.State == WordState.Deleted)).ToList(),
            times);
    }

    // ── Small helpers ────────────────────────────────────────────────────────

    private readonly record struct Span(DateTimeOffset From, DateTimeOffset To)
    {
        public bool Has(DateTimeOffset t) => t >= From && t < To;
    }

    private static AnswerFigures Sum(IEnumerable<ProgressHistory.Exercise> exercises) =>
        exercises.Aggregate(default(AnswerFigures), (sum, e) => sum + e.Answers);

    private static DecisionFigures Judge(IEnumerable<ProgressHistory.Decision> decisions) =>
        decisions.Aggregate(default(DecisionFigures), (sum, d) =>
            d.Passed ? sum with { Passed = sum.Passed + 1 } : sum with { Failed = sum.Failed + 1 });

    private static double? Round(double? share) => share is { } v ? Math.Round(v, 4) : null;

    private static string Date(DateOnly day) => day.ToString("yyyy-MM-dd");
}
