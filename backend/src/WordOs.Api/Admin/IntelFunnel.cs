using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Users;
using WordOs.Domain.Words;

namespace WordOs.Api.Admin;

// ── Shapes ───────────────────────────────────────────────────────────────────

/// <summary>Why some of those who did not reach a stage did not.</summary>
/// <param name="Lost">
/// False for the ones who may still arrive — active, waiting out a spaced gap —
/// or who arrived after the measurement window. They are in the drop-off, which
/// is arithmetic, and not in the loss, which is a judgement.
/// </param>
public sealed record StopReason(string Key, string Label, int Count, bool Lost);

/// <param name="Conversion">Share of the stage before that reached this one.</param>
/// <param name="DropOff">One less the conversion.</param>
/// <param name="Share">Share of the first stage.</param>
/// <param name="Missing">Reached the stage before and not this one.</param>
/// <param name="Lost">Of those, the ones with no sign they are still coming.</param>
/// <param name="AvgFromStartMs">Mean time from the first stage to this one.</param>
/// <param name="AvgFromPreviousMs">Mean time from the stage before.</param>
/// <param name="TimeSample">How many the times are measured over.</param>
public sealed record FunnelRow(
    string Key, string Label, string Hint, int Count,
    double? Conversion, double? DropOff, double? Share, int Missing, int Lost,
    double? AvgFromStartMs, double? MedianFromStartMs, double? AvgFromPreviousMs, double? MedianFromPreviousMs, int TimeSample,
    IReadOnlyList<StopReason> Reasons);

/// <summary>The step that loses the most, named from the stage it loses them after.</summary>
/// <param name="LossRate">Lost over reached — not the drop-off, which also counts those still on their way.</param>
public sealed record WorstStep(string From, string FromLabel, string To, string ToLabel, int Lost, int Reached, double LossRate);

public sealed record FunnelResult(
    int Population, int TooRecent, IReadOnlyList<FunnelRow> Stages, WorstStep? MostLost, WorstStep? Steepest);

public sealed record StageTime(string Key, string Label, string Level, int Sample, double? AvgMs, double? MedianMs, double? P90Ms, string Hint);

public sealed record SkillStep(
    string Skill, int Position, int Arrived, int Started, int Passed, int Students,
    double? StartRate, double? PassRate, double? DropOff, int Lost,
    double? MedianToStartMs, double? MedianToPassMs, IReadOnlyList<StopReason> Reasons);

public sealed record BreakdownRow(string Value, string Label, int Size, IReadOnlyList<int> Counts, double? Reached, WorstStep? MostLost);

public sealed record Breakdown(string Key, string Label, string Note, IReadOnlyList<BreakdownRow> Rows);

public sealed record Share(int Count, int Of, double? Rate);

public sealed record CohortPerformance(
    string Cohort, string Until, int Size, int Measured, bool Open,
    Share FirstWord, Share FirstPractice, Share FirstSkill, Share FirstActive,
    Share D1, Share D7, Share D30);

/// <summary>
/// The learner's activation funnel: the one definition of its stages
/// (ADR-144), which the Overview, the funnel page, the cohort filters and the
/// investigator all read.
/// </summary>
public static class Funnel
{
    public const string Registered = "registered";
    public const string FirstWord = "first_word";
    public const string FirstPractice = "first_practice";
    public const string FirstSkillPassed = "first_skill_passed";
    public const string SecondSkillPassed = "second_skill_passed";
    public const string FirstActive = "first_active";

    public static readonly IReadOnlyList<(string Key, string Label, string Hint)> Stages =
    [
        (Registered, "التسجيل", "أنشأ حسابًا"),
        (FirstWord, "أول كلمة", "أضاف كلمة واحدة على الأقل"),
        (FirstPractice, "أول تمرين", "فتح أول تمرين مهارة، دون التدريب الحر"),
        (FirstSkillPassed, "أول مهارة مجتازة", "اجتازت له كلمة مهارتها الأولى"),
        (SecondSkillPassed, "ثاني مهارة مجتازة", "اجتاز مهارة أخرى مختلفة"),
        (FirstActive, "أول كلمة Active", "اجتازت له كلمة المهارات الخمس"),
    ];

    public static string LabelOf(string key) => Stages.FirstOrDefault(s => s.Key == key).Label ?? key;

    public static bool Reached(IntelDataset data, User u, string stage)
    {
        var index = Stages.ToList().FindIndex(s => s.Key == stage);
        return index >= 0 && Furthest(data.JourneyOf(u), null) >= index;
    }

    /// <summary>The last stage this learner reached.</summary>
    public static string StageOf(IntelDataset data, User u) => Stages[Furthest(data.JourneyOf(u), null)].Key;

    /// <summary>When a learner first did each thing; null where they have not.</summary>
    public static DateTimeOffset?[] Journey(IntelDataset data, User u, SkillType? skill = null)
    {
        var words = data.WordsOf(u.Id);
        var passes = words.SelectMany(w => w.Events).Where(e => e.Type == WordEventType.SkillPassed).ToList();
        var practice = data.EventsOf(u.Id).Where(e => e.Name == AnalyticsEventNames.PracticeStarted
                && (skill is null || e.Skill == skill)
                && IntelMetrics.Prop<bool?>(e, "practice") != true)
            .Min(e => (DateTimeOffset?)e.OccurredAt);
        var added = words.Min(w => (DateTimeOffset?)w.AddedAt);
        var active = words.SelectMany(w => w.Events).Where(e => e.Type == WordEventType.EnteredActive)
            .Min(e => (DateTimeOffset?)e.CreatedAt);

        if (skill is { } s)
        {
            return
            [
                u.CreatedAt, added,
                words.Select(w => ArrivedAt(data, w, s)).Min(),
                practice,
                passes.Where(e => e.Skill == s).Min(e => (DateTimeOffset?)e.CreatedAt),
                active,
            ];
        }

        // The second *different* skill: passing Reading for a second word is
        // more of the first step, not the next one.
        var bySkill = passes.GroupBy(e => e.Skill).Select(g => g.Min(e => e.CreatedAt)).Order().ToList();
        return
        [
            u.CreatedAt, added, practice,
            bySkill.Count > 0 ? bySkill[0] : null,
            bySkill.Count > 1 ? bySkill[1] : null,
            active,
        ];
    }

    /// <summary>
    /// The furthest stage reached, optionally within a window of the start.
    /// </summary>
    /// <remarks>
    /// Reaching a later stage is proof of the earlier ones, so a learner whose
    /// first exercise left no record — abandoned before that was kept — is not
    /// dropped from the stages they demonstrably went on to.
    /// </remarks>
    public static int Furthest(DateTimeOffset?[] journey, TimeSpan? window)
    {
        var start = journey[0]!.Value;
        for (var i = journey.Length - 1; i > 0; i--)
            if (journey[i] is { } t && (window is null || t - start <= window)) return i;
        return 0;
    }

    /// <summary>When a word came to stand at a skill, or null if it never has.</summary>
    public static DateTimeOffset? ArrivedAt(IntelDataset data, Word w, SkillType skill)
    {
        var order = data.Config.SkillsOrder;
        if (order[0] == skill) return w.AddedAt;

        var here = w.Events.Where(e => e.Skill == skill).Min(e => (DateTimeOffset?)e.CreatedAt);
        if (here is null && w.CurrentSkill != skill) return null;

        // The pass that brought it here: the last one before anything happened
        // at this skill.
        return w.Events.Where(e => e.Type == WordEventType.SkillPassed && e.Skill != skill
                                   && (here is null || e.CreatedAt <= here))
            .Max(e => (DateTimeOffset?)e.CreatedAt) ?? here ?? w.AddedAt;
    }
}

/// <summary>
/// The learning funnel: where learners stop, where words stop, and which of the
/// two it was (ADR-144).
/// </summary>
/// <remarks>
/// <para><b>Who is counted.</b> Learners by the day they <i>registered</i>, words
/// by the day they were <i>added</i>, each within the page's date range. A funnel
/// over everyone who was active would mix a cohort in its first week with one in
/// its sixth month. Choosing one registration week replaces the range.</para>
///
/// <para><b>For how long.</b> Either until now, or within N days of the start.
/// With N, anyone who has not yet had N days is left out and counted as too
/// recent, so every stage and every cohort is given the same time. A word needs
/// at least <see cref="MinimumDaysToActive"/> days to become Active however well
/// it goes, so a shorter window reads zero by construction, and says so.</para>
///
/// <para><b>Times</b> leave out learners whose schedule the Owner moved forward
/// (ADR-037): their pipeline took an afternoon.</para>
/// </remarks>
public sealed class IntelFunnel
{
    private readonly IntelScope _scope;
    private readonly IntelDataset _data;
    private readonly TimeSpan? _window;
    private readonly SkillType? _skill;
    private readonly HashSet<Guid> _moved;
    private readonly List<User> _students;
    private readonly List<(Word Word, DateTimeOffset?[] Times)> _words;
    private readonly int _recentStudents;
    private readonly int _recentWords;

    public IntelFunnel(IntelScope scope, int? windowDays)
    {
        _scope = scope;
        _data = scope.Data;
        _skill = scope.Skill;
        WindowDays = windowDays is > 0 and <= 365 ? windowDays : null;
        _window = WindowDays is { } d ? TimeSpan.FromDays(d) : null;
        _moved = _data.Activity.Where(a => a.Type == ActivityType.ScheduleAdvanced).Select(a => a.UserId).ToHashSet();

        bool Ripe(DateTimeOffset start) => _window is null || _data.Now - start >= _window;

        // A chosen registration week takes the place of the date range: those
        // learners, and every word they have added since.
        bool InRange(DateTimeOffset t) => scope.Filter.Cohort is not null || scope.Period.Contains(t);

        var joined = scope.Learners.Where(u => InRange(u.CreatedAt)).ToList();
        _students = joined.Where(u => Ripe(u.CreatedAt)).ToList();
        _recentStudents = joined.Count - _students.Count;

        var added = scope.Words.Where(w => InRange(w.AddedAt)).ToList();
        _words = added.Where(w => Ripe(w.AddedAt)).Select(w => (w, WordJourney(w))).ToList();
        _recentWords = added.Count - _words.Count;
    }

    public int? WindowDays { get; }

    /// <summary>The fewest days a word can take: one gap between each two skills.</summary>
    public int MinimumDaysToActive => _data.Config.SkillIntervalDays * (_data.Config.SkillsOrder.Count - 1);

    // ── Students ─────────────────────────────────────────────────────────────

    private IReadOnlyList<(string Key, string Label, string Hint)> StudentStages => _skill is not { } s
        ? Funnel.Stages
        :
        [
            Funnel.Stages[0], Funnel.Stages[1],
            ("arrived", $"وصل إلى {s}", $"وصلت له كلمة إلى {s}"),
            (Funnel.FirstPractice, $"أول تمرين {s}", $"فتح تمرين {s}"),
            (Funnel.FirstSkillPassed, $"اجتاز {s}", $"اجتازت له كلمة {s}"),
            Funnel.Stages[5],
        ];

    private DateTimeOffset?[] JourneyOf(User u) => _skill is null ? _data.JourneyOf(u) : Funnel.Journey(_data, u, _skill);

    public FunnelResult Students() => Build(StudentStages, _students, JourneyOf, u => _moved.Contains(u.Id), WhyStudent, _recentStudents);

    /// <summary>Gone: nothing since <see cref="AdminIntelOptions.InactiveDays"/> ago, registering included.</summary>
    private bool Inactive(Guid userId)
    {
        var joined = _data.LearnerById(userId)!.CreatedAt;
        var last = _data.LastActiveAt(userId) is { } seen && seen > joined ? seen : joined;
        return _data.Now - last >= TimeSpan.FromDays(_data.Options.InactiveDays);
    }

    /// <summary>Why a learner who reached stage <paramref name="i"/>−1 has not reached <paramref name="i"/>.</summary>
    private (string Key, string Label, bool Lost) WhyStudent(User u, DateTimeOffset?[] journey, int i)
    {
        if (Funnel.Furthest(journey, null) >= i) return Late;
        if (!Inactive(u.Id)) return ("still_active", "ما زال نشطًا", false);

        var key = StudentStages[i].Key;
        var words = _data.WordsOf(u.Id);
        switch (key)
        {
            case Funnel.FirstWord:
                return u.OnboardingStage != OnboardingStage.Complete
                    ? ("onboarding_incomplete", "توقف قبل إكمال الإعداد", true)
                    : ("no_word", "أكمل الإعداد ولم يضف كلمة", true);
            case "arrived":
                return ("not_arrived", "توقف في مهارة سابقة", true);
            case Funnel.FirstPractice:
                return words.All(w => w.State == WordState.Deleted)
                    ? ("words_deleted", "حذف كلماته", true)
                    : ("not_opened", "أضاف كلمات ولم يفتح تمرينًا", true);
            case Funnel.FirstSkillPassed:
                if (words.SelectMany(w => w.Events).Any(e => e.Type == WordEventType.SkillFailed && (_skill is null || e.Skill == _skill)))
                    return ("failed", "أنهى التمرين ولم تجتز كلماته", true);
                return _data.LearningOf(u.Id).Any(l => l.Kind == "skill" && (_skill is null || l.Skill == _skill))
                    ? ("unfinished", "أجاب ولم يكمل التمرين", true)
                    : ("unanswered", "فتح التمرين ولم يُجب", true);
            case Funnel.SecondSkillPassed:
                var passed = words.SelectMany(w => w.Events).Where(e => e.Type == WordEventType.SkillPassed).Select(e => e.Skill).ToHashSet();
                return words.SelectMany(w => w.Events).Any(e => e.Type == WordEventType.SkillStarted && !passed.Contains(e.Skill))
                    ? ("second_failed", "جرّب المهارة الثانية ولم يجتزها", true)
                    : ("never_returned", "لم يعد بعد المهارة الأولى", true);
            default:
                return ("stopped_midway", "توقف قبل أن تكتمل كلمة", true);
        }
    }

    // ── Words ────────────────────────────────────────────────────────────────

    private IReadOnlyList<(string Key, string Label, string Hint)> WordStages => _skill is not { } s
        ?
        [
            ("added", "أُضيفت", "كلمات أُضيفت في الفترة، ومنها ما حُذف لاحقًا"),
            ("meaning", "اختير معناها", "لا تُحفظ كلمة في WordOS دون معنى، فهذه المرحلة تساوي الإضافة دائمًا"),
            ("first_started", "بدأ أول تمرين", "دخلت الكلمة أول تمرين لها"),
            ("first_passed", "اجتازت أول مهارة", "أول SkillPassed للكلمة"),
            ("second_passed", "اجتازت ثاني مهارة", "مهارتان مختلفتان"),
            ("all_passed", "اجتازت المهارات الخمس", "كل مهارات المسار"),
            ("activated", "أصبحت Active", "يحدث في لحظة اجتياز المهارة الأخيرة، فيساوي المرحلة السابقة"),
        ]
        :
        [
            ("added", "أُضيفت", "كلمات أُضيفت في الفترة، ومنها ما حُذف لاحقًا"),
            ("meaning", "اختير معناها", "لا تُحفظ كلمة في WordOS دون معنى"),
            ("arrived", $"وصلت إلى {s}", $"صار دورها {s}"),
            ("first_started", $"بدأ تمرين {s}", $"دخلت تمرين {s}"),
            ("first_passed", $"اجتازت {s}", $"قرار {s}"),
            ("activated", "أصبحت Active", "اجتازت المهارات الخمس"),
        ];

    private DateTimeOffset?[] WordJourney(Word w)
    {
        DateTimeOffset? meaning = string.IsNullOrWhiteSpace(w.Meaning) ? null : w.AddedAt;
        var started = w.Events.Where(e => e.Type == WordEventType.SkillStarted && (_skill is null || e.Skill == _skill))
            .Min(e => (DateTimeOffset?)e.CreatedAt);
        var active = w.Events.Where(e => e.Type == WordEventType.EnteredActive).Min(e => (DateTimeOffset?)e.CreatedAt);
        var passes = Passes(w);

        if (_skill is { } s)
            return [w.AddedAt, meaning, Funnel.ArrivedAt(_data, w, s), started,
                passes.Where(p => p.Skill == s).Select(p => (DateTimeOffset?)p.At).FirstOrDefault(), active];

        var all = _data.Config.SkillsOrder.Count;
        return [w.AddedAt, meaning, started,
            passes.Count > 0 ? passes[0].At : null, passes.Count > 1 ? passes[1].At : null,
            passes.Count >= all ? passes[all - 1].At : null, active];
    }

    /// <summary>The first time a word passed each skill, in the order it did.</summary>
    private static List<(SkillType Skill, DateTimeOffset At)> Passes(Word w) => w.Events
        .Where(e => e.Type == WordEventType.SkillPassed && e.Skill is not null)
        .GroupBy(e => e.Skill!.Value).Select(g => (g.Key, g.Min(e => e.CreatedAt)))
        .OrderBy(p => p.Item2).ToList();

    public FunnelResult Words() => Build(WordStages, _words, w => w.Times, w => _moved.Contains(w.Word.UserId),
        (w, times, i) => Funnel.Furthest(times, null) >= i ? Late : WhyWord(w.Word), _recentWords);

    /// <summary>
    /// Why a word that is not Active is where it is: the learner left, or the
    /// learner is here and the word is not moving.
    /// </summary>
    private (string Key, string Label, bool Lost) WhyWord(Word w)
    {
        if (w.State == WordState.Deleted) return ("deleted", "حذفها المتعلم", true);

        var state = w.CurrentSkill is { } skill ? w.Skills.FirstOrDefault(s => s.Skill == skill) : null;
        if (state?.AvailableAt is { } at && at > _data.Now) return ("waiting", "تنتظر الفجوة الزمنية", false);
        if (Inactive(w.UserId)) return ("learner_stopped", "المتعلم توقف عن التطبيق", true);
        return state is { Attempts: > 0 }
            ? ("struggling", "المتعلم نشط والكلمة تتعثر في مهارتها", true)
            : ("not_practised", "المتعلم نشط ولم يفتح تمرينها المستحق", true);
    }

    /// <summary>Every word that is not Active, filed once: did the learner stop, or the word?</summary>
    public IReadOnlyList<StopReason> WordLoss() => Count(_words
        .Where(w => w.Word.Events.All(e => e.Type != WordEventType.EnteredActive)).Select(w => WhyWord(w.Word)));

    /// <summary>The five skills in order: how many words arrived, were practised and passed.</summary>
    public IReadOnlyList<SkillStep> BySkill() => _data.Config.SkillsOrder.Select((skill, index) =>
    {
        bool In(Word w, DateTimeOffset? t) => t is { } at && (_window is null || at - w.AddedAt <= _window);

        var rows = _words.Select(x => x.Word).Select(w => (Word: w,
                Arrived: Funnel.ArrivedAt(_data, w, skill),
                Started: w.Events.Where(e => e.Skill == skill && e.Type == WordEventType.SkillStarted).Min(e => (DateTimeOffset?)e.CreatedAt),
                Passed: w.Events.Where(e => e.Skill == skill && e.Type == WordEventType.SkillPassed).Min(e => (DateTimeOffset?)e.CreatedAt)))
            .Where(r => In(r.Word, r.Arrived)).ToList();
        var passed = rows.Where(r => In(r.Word, r.Passed)).ToList();
        var started = rows.Where(r => In(r.Word, r.Started) || In(r.Word, r.Passed)).ToList();
        var reasons = Count(rows.Where(r => !In(r.Word, r.Passed)).Select(r => r.Passed is not null ? Late : WhyWord(r.Word)));
        var timed = rows.Where(r => !_moved.Contains(r.Word.UserId)).ToList();

        return new SkillStep(skill.ToWire(), index + 1, rows.Count, started.Count, passed.Count,
            rows.Select(r => r.Word.UserId).Distinct().Count(),
            IntelMetrics.Ratio(started.Count, rows.Count), IntelMetrics.Ratio(passed.Count, started.Count),
            rows.Count == 0 ? null : 1 - (double)passed.Count / rows.Count,
            reasons.Where(r => r.Lost).Sum(r => r.Count),
            IntelMetrics.Median(Gaps(timed.Select(r => (r.Arrived, r.Started)))),
            IntelMetrics.Median(Gaps(timed.Select(r => (r.Started, r.Passed)))), reasons);
    }).ToList();

    // ── Both ─────────────────────────────────────────────────────────────────

    private static readonly (string Key, string Label, bool Lost) Late = ("late", "وصل بعد نافذة القياس", false);

    private static List<StopReason> Count(IEnumerable<(string Key, string Label, bool Lost)> reasons) => reasons
        .GroupBy(r => r).Select(g => new StopReason(g.Key.Key, g.Key.Label, g.Count(), g.Key.Lost))
        .OrderByDescending(r => r.Count).ThenBy(r => r.Key).ToList();

    private static IEnumerable<double> Gaps(IEnumerable<(DateTimeOffset? From, DateTimeOffset? To)> pairs) => pairs
        .Where(p => p.From is not null && p.To is not null && p.To >= p.From)
        .Select(p => (p.To!.Value - p.From!.Value).TotalMilliseconds);

    private FunnelResult Build<T>(
        IReadOnlyList<(string Key, string Label, string Hint)> stages, IReadOnlyList<T> population,
        Func<T, DateTimeOffset?[]> journeyOf, Func<T, bool> moved,
        Func<T, DateTimeOffset?[], int, (string, string, bool)> why, int tooRecent)
    {
        var all = population.Select(x => (Item: x, Times: journeyOf(x))).Select(x => (x.Item, x.Times, At: Funnel.Furthest(x.Times, _window))).ToList();
        var rows = new List<FunnelRow>();

        for (var i = 0; i < stages.Count; i++)
        {
            var here = all.Where(x => x.At >= i).ToList();
            var before = i == 0 ? here : all.Where(x => x.At >= i - 1).ToList();
            var reasons = i == 0 ? [] : Count(before.Where(x => x.At < i).Select(x => why(x.Item, x.Times, i)));
            var timed = here.Where(x => !moved(x.Item) && x.Times[i] is not null).ToList();
            var fromStart = i == 0 ? [] : Gaps(timed.Select(x => (x.Times[0], x.Times[i]))).ToList();
            var fromPrevious = i == 0 ? [] : Gaps(timed.Select(x => (x.Times[i - 1], x.Times[i]))).ToList();
            var conversion = i == 0 ? null : IntelMetrics.Ratio(here.Count, before.Count);

            rows.Add(new FunnelRow(stages[i].Key, stages[i].Label, stages[i].Hint, here.Count,
                conversion, conversion is { } c ? 1 - c : null, IntelMetrics.Ratio(here.Count, all.Count),
                before.Count - here.Count, reasons.Where(r => r.Lost).Sum(r => r.Count),
                IntelMetrics.Mean(fromStart), IntelMetrics.Median(fromStart),
                IntelMetrics.Mean(fromPrevious), IntelMetrics.Median(fromPrevious), fromStart.Count, reasons));
        }

        var (most, steepest) = Worst(rows);
        return new FunnelResult(all.Count, tooRecent, rows, most, steepest);
    }

    /// <summary>
    /// The step that lost the most people or words, and the one that lost the
    /// largest share — which is only asked of steps enough of them reached.
    /// </summary>
    private (WorstStep? MostLost, WorstStep? Steepest) Worst(IReadOnlyList<FunnelRow> rows)
    {
        var steps = Enumerable.Range(1, rows.Count - 1).Where(i => rows[i].Lost > 0)
            .Select(i => new WorstStep(rows[i - 1].Key, rows[i - 1].Label, rows[i].Key, rows[i].Label,
                rows[i].Lost, rows[i - 1].Count, (double)rows[i].Lost / rows[i - 1].Count)).ToList();
        return (steps.MaxBy(s => s.Lost),
            steps.Where(s => s.Reached >= _data.Options.MinimumSample).MaxBy(s => s.LossRate));
    }

    // ── Time between stages ──────────────────────────────────────────────────

    public IReadOnlyList<StageTime> Times()
    {
        var learners = _students.Where(u => !_moved.Contains(u.Id)).Select(u => _data.JourneyOf(u)).ToList();
        var words = _words.Select(w => w.Word).Where(w => !_moved.Contains(w.UserId)).ToList();
        var passes = words.Select(Passes).ToList();

        StageTime Of(string key, string label, string level, string hint, IEnumerable<(DateTimeOffset?, DateTimeOffset?)> pairs)
        {
            var ms = Gaps(pairs).Where(v => _window is null || v <= _window.Value.TotalMilliseconds).ToList();
            return new(key, label, level, ms.Count, IntelMetrics.Mean(ms), IntelMetrics.Median(ms), IntelMetrics.Percentile(ms, 0.9), hint);
        }

        DateTimeOffset? First(Word w, WordEventType type) =>
            w.Events.Where(e => e.Type == type).Min(e => (DateTimeOffset?)e.CreatedAt);

        var list = new List<StageTime>
        {
            Of("registration_to_word", "من التسجيل إلى أول كلمة", "student", "لكل متعلم أضاف كلمة", learners.Select(j => (j[0], j[1]))),
            Of("word_to_practice_student", "من أول كلمة إلى أول تمرين", "student", "لكل متعلم فتح تمرينًا", learners.Select(j => (j[1], j[2]))),
            Of("practice_to_skill", "من أول تمرين إلى أول مهارة مجتازة", "student", "لكل متعلم اجتاز مهارة", learners.Select(j => (j[2], j[3]))),
            Of("skill_to_skill_student", "من المهارة الأولى إلى الثانية", "student", "لكل متعلم اجتاز مهارتين", learners.Select(j => (j[3], j[4]))),
            Of("registration_to_active", "من التسجيل إلى أول كلمة Active", "student", "لكل متعلم فعّل كلمة", learners.Select(j => (j[0], j[5]))),
            Of("word_to_practice", "من إضافة الكلمة إلى أول تمرين لها", "word", "لكل كلمة دخلت تمرينًا", words.Select(w => ((DateTimeOffset?)w.AddedAt, First(w, WordEventType.SkillStarted)))),
            Of("practice_to_pass", "من أول تمرين للكلمة إلى أول مهارة", "word", "لكل كلمة اجتازت مهارة", words.Zip(passes).Select(x => (First(x.First, WordEventType.SkillStarted), x.Second.Count > 0 ? x.Second[0].At : (DateTimeOffset?)null))),
            Of("between_skills", "بين كل مهارتين متتاليتين", "word", $"لا تقل عن {_data.Config.SkillIntervalDays} يوم — الفجوة المضبوطة",
                passes.SelectMany(p => p.Zip(p.Skip(1), (a, b) => ((DateTimeOffset?)a.At, (DateTimeOffset?)b.At)))),
        };

        var order = _data.Config.SkillsOrder;
        for (var i = 1; i < order.Count; i++)
        {
            var (from, to) = (order[i - 1], order[i]);
            list.Add(Of($"between_{from.ToWire().ToLowerInvariant()}_{to.ToWire().ToLowerInvariant()}", $"{from} ← {to}", "skill_gap", "من اجتياز الأولى إلى اجتياز الثانية",
                passes.Select(p => (p.Where(x => x.Skill == from).Select(x => (DateTimeOffset?)x.At).FirstOrDefault(),
                    p.Where(x => x.Skill == to).Select(x => (DateTimeOffset?)x.At).FirstOrDefault()))));
        }

        list.Add(Of("word_to_active", "من إضافة الكلمة إلى Active", "word", $"لا تقل عن {MinimumDaysToActive} أيام",
            words.Select(w => ((DateTimeOffset?)w.AddedAt, First(w, WordEventType.EnteredActive)))));
        return list;
    }

    // ── Who drops off ────────────────────────────────────────────────────────

    /// <summary>The learner funnel, split by what a learner started with.</summary>
    public IReadOnlyList<Breakdown> Breakdowns()
    {
        Breakdown By(string key, string label, string note, Func<User, string> of, Func<string, string>? name = null) =>
            new(key, label, note, _students.GroupBy(of).Select(g =>
                {
                    var r = Build(StudentStages, g.ToList(), JourneyOf, _ => true, WhyStudent, 0);
                    return new BreakdownRow(g.Key, name?.Invoke(g.Key) ?? g.Key, g.Count(),
                        r.Stages.Select(s => s.Count).ToList(), r.Stages[^1].Share, r.MostLost);
                })
                .OrderByDescending(r => r.Size).ThenBy(r => r.Value, StringComparer.Ordinal).ToList());

        static string Unknown(string v) => v == LearnerOrigin.Unknown ? "غير معروف" : v;

        return
        [
            By("platform", "المنصة", "أول منصة ظهر عليها المتعلم", u => _data.OriginOf(u.Id).Platform, Unknown),
            By("version", "إصدار التطبيق", "أول إصدار ظهر به المتعلم. لو أُخذ الأحدث لبدا كل إصدار جديد أفضل، لأن من يبقى هو من يُحدّث", u => _data.OriginOf(u.Id).Version, Unknown),
            By("level", "المستوى", "مستوى Reading الحالي، والمُقاس إن وُجد", u => IntelDataset.LevelOf(u)?.ToWire() ?? LearnerOrigin.Unknown, v => Unknown(v).Replace("_PLUS", "+")),
            By("activity", "النشاط", $"غير نشط = لا نشاط منذ {_data.Options.InactiveDays} أيام", u => Inactive(u.Id) ? "inactive" : "active", v => v == "active" ? "نشط" : "غير نشط"),
        ];
    }

    // ── Cohorts ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Learners grouped by when they registered: how far each group got, and
    /// whether it kept learning.
    /// </summary>
    /// <remarks>
    /// Whole weeks (from Saturday, as elsewhere) or single days, covering the
    /// page's date range — a half week compared with a full one is not a
    /// comparison.
    /// </remarks>
    public IReadOnlyList<CohortPerformance> Cohorts(bool daily)
    {
        var span = daily ? 1 : 7;
        var today = _data.Day(_data.Now);
        DateOnly StartOf(DateOnly d) => daily ? d : IntelDataset.WeekOf(d);

        var first = StartOf(_data.Day(_scope.Period.From));
        var last = StartOf(_data.Day(_scope.Period.To.AddTicks(-1)));
        if (_scope.Filter.Cohort is not null && _scope.Learners.Count > 0)
            (first, last) = (StartOf(_scope.Learners.Min(u => _data.Day(u.CreatedAt))), StartOf(_scope.Learners.Max(u => _data.Day(u.CreatedAt))));

        return _scope.Learners
            .GroupBy(u => StartOf(_data.Day(u.CreatedAt)))
            .Where(g => g.Key >= first && g.Key <= last)
            .OrderByDescending(g => g.Key).Take(60)
            .Select(g =>
            {
                var all = g.ToList();
                var measured = all.Where(u => _window is null || _data.Now - u.CreatedAt >= _window).ToList();
                var at = measured.Select(u => Funnel.Furthest(_data.JourneyOf(u), _window)).ToList();
                Share Reached(string stage)
                {
                    var index = Funnel.Stages.ToList().FindIndex(s => s.Key == stage);
                    var n = at.Count(x => x >= index);
                    return new(n, measured.Count, IntelMetrics.Ratio(n, measured.Count));
                }

                return new CohortPerformance(g.Key.ToString("yyyy-MM-dd"), g.Key.AddDays(span - 1).ToString("yyyy-MM-dd"),
                    all.Count, measured.Count,
                    // Still has learners for whom the last stage was not yet possible.
                    Open: g.Key.AddDays(span - 1 + (WindowDays ?? MinimumDaysToActive)) >= today,
                    Reached(Funnel.FirstWord), Reached(Funnel.FirstPractice), Reached(Funnel.FirstSkillPassed), Reached(Funnel.FirstActive),
                    LearningRetention(_data, all, 1, _data.Now), LearningRetention(_data, all, 7, _data.Now), LearningRetention(_data, all, 30, _data.Now));
            }).ToList();
    }

    /// <summary>
    /// Of these learners, the share who <i>learned</i> again around day
    /// <paramref name="n"/> after registering.
    /// </summary>
    /// <remarks>
    /// <para>Learned: a learning session (ADR-143), so something was answered.
    /// Opening the app is <see cref="IntelMetrics.RetentionAt"/>'s question, and
    /// a different one.</para>
    ///
    /// <para>The window is day n and as many days after it as the gap between
    /// two skills. The pipeline itself tells a learner with one word to come
    /// back in two days, and counting exactly day 1 would report following that
    /// as leaving. It is the same width for every cohort, and a learner is
    /// counted only once the whole window has passed — so an old cohort is not
    /// flattered by having had longer to return.</para>
    /// </remarks>
    public static Share LearningRetention(IntelDataset data, IEnumerable<User> learners, int n, DateTimeOffset asOf)
    {
        var end = n + data.Config.SkillIntervalDays;
        var today = data.Day(asOf);
        var eligible = learners.Where(u => data.Day(u.CreatedAt).AddDays(end) < today).ToList();
        var back = eligible.Count(u =>
        {
            var joined = data.Day(u.CreatedAt).DayNumber;
            return data.LearningOf(u.Id).Any(l => data.Day(l.StartedAt).DayNumber - joined is var d && d >= n && d <= end);
        });
        return new(back, eligible.Count, IntelMetrics.Ratio(back, eligible.Count));
    }

    // ── The people and the words behind a step ───────────────────────────────

    /// <summary>Learners who reached the stage before <paramref name="stage"/> and not it.</summary>
    public IReadOnlyList<(User User, StopReason Why)>? StoppedStudents(string stage)
    {
        var i = StudentStages.ToList().FindIndex(s => s.Key == stage);
        if (i < 1) return null;
        return _students.Select(u => (u, j: JourneyOf(u))).Where(x => Funnel.Furthest(x.j, _window) == i - 1)
            .Select(x => (x.u, WhyStudent(x.u, x.j, i)))
            .Select(x => (x.u, new StopReason(x.Item2.Key, x.Item2.Label, 1, x.Item2.Lost)))
            .OrderByDescending(x => x.Item2.Lost).ThenByDescending(x => x.u.CreatedAt).ToList();
    }

    public IReadOnlyList<(Word Word, StopReason Why)>? StoppedWords(string stage)
    {
        var i = WordStages.ToList().FindIndex(s => s.Key == stage);
        if (i < 1) return null;
        return _words.Where(x => Funnel.Furthest(x.Times, _window) == i - 1)
            .Select(x => (x.Word, Funnel.Furthest(x.Times, null) >= i ? Late : WhyWord(x.Word)))
            .Select(x => (x.Word, new StopReason(x.Item2.Key, x.Item2.Label, 1, x.Item2.Lost)))
            .OrderByDescending(x => x.Item2.Lost).ThenByDescending(x => x.Word.AddedAt).ToList();
    }
}

/// <summary>What a learner's phone was when they were first seen on one.</summary>
public sealed record LearnerOrigin(string Platform, string Version)
{
    public const string Unknown = "unknown";
}
