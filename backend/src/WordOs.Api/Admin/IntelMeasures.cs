using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Words;

namespace WordOs.Api.Admin;

/// <summary>A value, and how many cases it was computed from.</summary>
/// <param name="Sample">The denominator — learners, sessions, answers — named by <see cref="MeasureDef.SampleUnit"/>.</param>
public sealed record MeasureValue(double? Value, int Sample);

/// <summary>
/// One metric in the dictionary (brief §15).
/// </summary>
/// <param name="Formula">How it is computed, in words the product manager can check against a row.</param>
/// <param name="Source">The tables it reads.</param>
/// <param name="Limitation">What it cannot see, or since when it is meaningful.</param>
/// <param name="Revised">When this definition last changed — the date a series may break.</param>
public sealed record MeasureDef(
    string Key, string Label, string Area, string Format, bool GoodWhenUp,
    string Definition, string Formula, string Source, string SampleUnit,
    string? Limitation, string Revised)
{
    internal Func<IntelScope, MeasureValue> Compute { get; init; } = _ => new(null, 0);

    /// <summary>
    /// A count that grows with the window — sessions, words, events — and so
    /// may be scaled to compare windows of different lengths. Distinct learners
    /// and rates are not: twice the days is not twice the learners.
    /// </summary>
    public bool Additive { get; init; }
}

/// <summary>
/// The metric dictionary, and the one way a metric is computed for any
/// population and window (ADR-132).
/// </summary>
/// <remarks>
/// <para>Decisions and changes promise to move metrics, and the promise is
/// only checkable if "abandonment" means the same thing when the decision is
/// written, when it is evaluated, on the Skills page and in the AI's
/// evidence. So every metric a decision may name is defined here once, with
/// its formula and its blind spots, and the Settings page prints this list
/// verbatim — the dictionary cannot drift from the code because it <i>is</i>
/// the code.</para>
///
/// <para>Each definition reuses the page computations where one exists
/// (<see cref="IntelMetrics.SkillSummaryFor"/>, <see cref="IntelMetrics.RetentionAt"/>)
/// rather than restating them.</para>
/// </remarks>
public static class IntelMeasures
{
    private const string Revised = "2026-11-03";

    /// <summary>ADR-143: one event per open, per session and per answer.</summary>
    private const string Standardised = "2026-12-19";

    /// <summary>ADR-148: what a learner sees of their own progress, and the same figures here.</summary>
    private const string StudentFigures = "2026-12-21";

    public static readonly IReadOnlyList<MeasureDef> Catalogue = Build();

    public static MeasureDef? Find(string key) => Catalogue.FirstOrDefault(m => m.Key == key);

    /// <summary>The headline metrics an evaluation always reports, to show what else moved.</summary>
    public static readonly IReadOnlyList<string> Guardrails =
        ["learning_learners", "sessions", "learning_minutes", "words_entered_active", "retention_d7"];

    private static List<MeasureDef> Build()
    {
        var list = new List<MeasureDef>
        {
            new("active_learners", "المستخدمون النشطون", "engagement", "int", true,
                "متعلم سُجّل له أي نشاط خلال الفترة.",
                "عدد المتعلمين الذين لهم يوم نشط واحد على الأقل داخل الفترة. النشاط = تسجيل دخول، أو تمرين، أو كلمة أضيفت، أو مراجعة، أو ملاحظة، أو حدث من التطبيق.",
                "activity_events, skill_sessions, words, weekly_reviews, feedback_messages, analytics_events", "متعلم",
                "فتح التطبيق دون أي فعل لا يُرى إلا من الإصدارات التي ترسل app_open.", Revised)
            { Compute = s => new(s.Learners.Count(u => ActiveIn(s, u.Id)), s.Learners.Count) },

            new("learning_learners", "النشطون تعليميًا", "engagement", "int", true,
                "متعلم كانت له جلسة تعلم واحدة على الأقل خلال الفترة.",
                "عدد المتعلمين الذين لهم حدث learning_session_started داخل الفترة، دون التدريب الحر: أجابوا عن سؤال واحد على الأقل في تمرين أو مراجعة.",
                "analytics_events", "متعلم", null, Standardised)
            { Compute = s => new(s.LearningIn().Select(l => l.UserId).Distinct().Count(), s.Learners.Count) },

            new("active_days", "أيام النشاط", "engagement", "int", true,
                "مجموع الأيام التي نشط فيها كل متعلم.",
                "لكل متعلم: عدد الأيام (بتوقيت التقارير) التي فيها نشاط داخل الفترة، ثم المجموع.",
                "كما في «المستخدمون النشطون»", "متعلم", null, Revised)
            { Additive = true, Compute = s => new(s.Learners.Sum(u => s.Data.ActiveDaysOf(u.Id).Count(d => s.Period.Contains(s.Data.StartOf(d)))), s.Learners.Count) },

            new("learning_days", "أيام التعلم", "engagement", "int", true,
                "مجموع الأيام التي أنهى فيها كل متعلم نشاط تعلم واحدًا على الأقل.",
                "لكل متعلم: الأيام (بتوقيت التقارير) التي فيها تمرين أو مراجعة أو تدريب اكتمل وأُجيب فيه، أو فيلم أسبوعي شوهد حتى نهايته، ثم المجموع. وهي الأيام نفسها التي تُحسب منها سلسلة الأيام في شاشة «تقدمي».",
                "skill_sessions, weekly_reviews, weekly_films, analytics_events", "متعلم",
                "التدريب الحر محسوب هنا وحده، لأن الفجوات بين المهارات قد تترك المتعلم دون كلمات مستحقة.", StudentFigures)
            { Additive = true, Compute = s => new(s.Learners.Sum(u => s.Data.LearningDaysOf(u.Id).Count(d => s.Period.Contains(s.Data.StartOf(d)))), s.Learners.Count) },

            new("app_opens", "مرات فتح التطبيق", "engagement", "int", true,
                "مرات وصول التطبيق إلى الواجهة قادمًا من الخلفية أو من الإغلاق.",
                "أحداث app_open داخل الفترة التي سبقها app_background أو صمت بطول مهلة الجلسة (SessionTimeoutMinutes). فتح يتكرر والتطبيق لم يغادر الشاشة لا يُعد.",
                "analytics_events", "فتح",
                "من الهاتف فقط. الإصدارات قبل ADR-143 كانت ترسل الحدث كلما استعاد التطبيق التركيز (شريط الإشعارات، نافذة إذن)، فأُزيل تكرارها من التاريخ. ولم تكن ترسله عند التشغيل من الإغلاق، فالعدد القديم قد يقل عن الواقع — «جلسات التطبيق» أدق له.", Standardised)
            { Additive = true, Compute = s => { var n = s.AppUse().Opens; return new(n, n); } },

            new("app_sessions", "جلسات التطبيق", "engagement", "int", true,
                "زيارات التطبيق: نشاط متصل لا يقطعه صمت بطول المهلة.",
                "لكل متعلم: تُقسم أحداثه كلما مر SessionTimeoutMinutes دون نشاط، ويُعد ما شارك الهاتف في تسجيله. فتح التطبيق لا يعني جلسة تعلم.",
                "analytics_events", "جلسة", "من الهاتف فقط.", Standardised)
            { Additive = true, Compute = s => { var n = s.AppUse().Sessions; return new(n, n); } },

            new("sessions", "جلسات التعلم", "engagement", "int", true,
                "تمارين ومراجعات أجاب فيها المتعلم فعلًا.",
                "عدد أحداث learning_session_started داخل الفترة، دون التدريب الحر. يُكتب الحدث مرة واحدة لكل تمرين أو مراجعة أسبوعية عند أول إجابة، ويبقى بعد حذف التمرين المنسحب منه.",
                "analytics_events", "جلسة",
                "تمرين فُتح ولم يُجب فيه عن شيء يظهر في «تمارين فُتحت» لا هنا.", Standardised)
            { Additive = true, Compute = s => { var n = s.LearningIn().Count(); return new(n, n); } },

            new("practices_started", "تمارين فُتحت", "engagement", "int", true,
                "تمارين مهارات فُتحت وبُني محتواها، أُجيب فيها أم لا.",
                "عدد أحداث practice_started داخل الفترة، دون التدريب الحر.",
                "analytics_events", "تمرين", null, Standardised)
            {
                Additive = true,
                Compute = s =>
                {
                    var n = s.EventsIn(AnalyticsEventNames.PracticeStarted)
                        .Count(e => IntelMetrics.Prop<bool?>(e, "practice") != true && (s.Skill is null || e.Skill == s.Skill));
                    return new(n, n);
                },
            },

            new("learning_minutes", "وقت التعلم الفعلي (دقائق)", "time", "num", true,
                "الوقت داخل جلسات التعلم والتطبيق على الشاشة.",
                "لكل جلسة تعلم: مجموع screen_left داخلها مطروحًا منه ما كان التطبيق فيه في الخلفية؛ وإلا الوقت النشط الذي قاسه الخادم (learning_session_ended)؛ وإلا مدة التمرين المكتمل إن كانت أقل من SessionCapMinutes.",
                "analytics_events, skill_sessions, weekly_reviews", "جلسة",
                "جلسة لم تكتمل ولم يرسل الهاتف وقتها تُستبعد ولا تُخمَّن.", Standardised)
            {
                Additive = true,
                Compute = s => new(Math.Round(IntelMetrics.LearningMinutes(s), 1),
                    s.LearningIn().Count(l => s.Data.LearningMs(l.Id) is not null)),
            },

            new("words_added", "الكلمات المضافة", "words", "int", true,
                "كلمات أضافها المتعلمون.",
                "عدد الكلمات التي AddedAt لها داخل الفترة، بما فيها التي حُذفت لاحقًا.",
                "words", "كلمة", null, Revised)
            {
                Additive = true,
                Compute = s =>
                {
                    var n = s.Words.Count(w => s.Period.Contains(w.AddedAt));
                    return new(n, n);
                },
            },

            new("words_entered_active", "كلمات دخلت Active", "words", "int", true,
                "كلمات أتمت المهارات الخمس خلال الفترة.",
                "عدد أحداث EnteredActive داخل الفترة. Mature وActive يحدثان في اللحظة نفسها في WordOS (ADR-125).",
                "word_events", "كلمة", null, Revised)
            {
                Additive = true,
                Compute = s =>
                {
                    var n = s.Words.SelectMany(w => w.Events)
                        .Count(e => e.Type == WordEventType.EnteredActive && s.Period.Contains(e.CreatedAt));
                    return new(n, n);
                },
            },

            new("days_to_active", "الأيام حتى Active (وسيط)", "words", "num", false,
                "كم يومًا استغرقت الكلمة من إضافتها حتى دخولها Active.",
                "للكلمات التي دخلت Active داخل الفترة: وسيط الأيام بين AddedAt وحدث EnteredActive. الفجوات المضبوطة بين المهارات تجعل الحد الأدنى نحو ثمانية أيام.",
                "words, word_events", "كلمة",
                "متعلمون قدّم المالك جدولهم (skip) يقصّرون المدة — يظهرون كما هم.", Revised)
            {
                Compute = s =>
                {
                    var days = s.Words.SelectMany(w => w.Events
                            .Where(e => e.Type == WordEventType.EnteredActive && s.Period.Contains(e.CreatedAt))
                            .Select(e => (e.CreatedAt - w.AddedAt).TotalDays))
                        .ToList();
                    return new(days.Count == 0 ? null : Math.Round(IntelMetrics.Median(days)!.Value, 1), days.Count);
                },
            },

            new("review_first_pass", "نجاح التذكر في المراجعة الأسبوعية", "retention", "pct", true,
                "الكلمات التي تذكرها المتعلم من أول محاولة في المراجعة الأسبوعية.",
                "مجموع FirstPassCorrect على مجموع TotalWords للمراجعات المكتملة داخل الفترة، دون مراجعات التدريب.",
                "weekly_reviews", "كلمة",
                "المراجعة تقيس فقط ولا تغير مسار الكلمة (R9).", Revised)
            {
                Compute = s =>
                {
                    var done = s.Reviews.Where(r => r.IsComplete && !r.IsPractice && r.CompletedAt is { } c && s.Period.Contains(c)).ToList();
                    var total = done.Sum(r => r.TotalWords);
                    return new(IntelMetrics.Ratio(done.Sum(r => r.FirstPassCorrect), total), total);
                },
            },

            new("notification_opens", "فتح الإشعار (كل الإصدارات)", "notifications", "int", true,
                "مرات فتح التطبيق من إشعار أو تذكير، من أي إصدار.",
                "عدد أحداث notification_opened داخل الفترة.",
                "analytics_events", "حدث",
                "لا يفرّق بين أنواع الإشعارات؛ الأدق منه notification_ctr، من الإصدار 1.5.0.", Revised)
            { Additive = true, Compute = s => Count(s, AnalyticsEventNames.NotificationOpened) },

            new("notification_conversion", "فتح → تمرين خلال وقت قصير (كل الإصدارات)", "notifications", "pct", true,
                "نسبة مرات الفتح التي تلاها بدء تمرين خلال وقت قصير.",
                "من أحداث notification_opened داخل الفترة: النسبة التي بدأ بعدها المتعلم نفسه تمرينًا خلال NotificationConversionMinutes. ارتباط زمني، لا دليل سببية.",
                "analytics_events, skill_sessions", "فتح تذكير", "التحويل من الإرسال، ونوع الإشعار، في notification_to_practice.", Revised)
            {
                Compute = s =>
                {
                    var opened = s.EventsIn(AnalyticsEventNames.NotificationOpened).ToList();
                    return new(IntelMetrics.Ratio(opened.Count(o => ConvertedAfter(s, o)), opened.Count), opened.Count);
                },
            },

            new("ai_fallback_rate", "اللجوء إلى البديل في الـAI", "ai", "pct", false,
                "تمارين لم يُكتب محتواها بالنموذج فاستُخدم البديل.",
                "نسبة التمارين التي بدأت داخل الفترة و UsedAiFallback فيها صحيح.",
                "skill_sessions", "تمرين", null, Revised)
            {
                Compute = s =>
                {
                    var all = s.SessionsIn().ToList();
                    return new(IntelMetrics.Ratio(all.Count(x => x.UsedAiFallback), all.Count), all.Count);
                },
            },

            new("api_errors", "أخطاء API", "technical", "int", false,
                "طلبات فشلت كما رآها التطبيق.",
                "عدد أحداث api_error داخل الفترة.",
                "analytics_events", "حدث", "من الهاتف فقط.", Revised)
            { Additive = true, Compute = s => Count(s, AnalyticsEventNames.ApiError) },
        };

        list.AddRange(IntelMissions.Measures);
        list.AddRange(IntelRewards.Measures);
        list.AddRange(IntelNotifications.Measures);

        foreach (var (n, label) in new[] { (1, "D1"), (7, "D7"), (30, "D30") })
        {
            list.Add(new($"retention_d{n}", $"Retention {label}", "retention", "pct", true,
                $"عودة المتعلم في اليوم {n} أو بعده.",
                $"من سجلوا قبل {n} يومًا على الأقل من نهاية الفترة: نسبة من نشطوا في اليوم {n} بعد التسجيل أو بعده (ADR-125).",
                "users ومصادر النشاط", "متعلم",
                "عودة إلى التطبيق، لا تذكّر للكلمات — ذلك «نجاح التذكر».", Revised)
            {
                Compute = s => new(IntelMetrics.RetentionAt(s, n, s.Period.To),
                    s.Learners.Count(u => s.Period.To - u.CreatedAt >= TimeSpan.FromDays(n))),
            });
        }

        foreach (var n in new[] { 1, 7, 30 })
        {
            list.Add(new($"learning_retention_d{n}", $"Learning Retention D{n}", "retention", "pct", true,
                $"من عاد وتعلّم حول اليوم {n} بعد التسجيل.",
                $"المؤهلون: من مرّت نافذتهم كاملة قبل نهاية الفترة. النافذة: اليوم {n} وما بعده بقدر فجوة المهارات (SkillIntervalDays). العائد: له جلسة تعلم داخل النافذة.",
                "users, analytics_events (learning_session_started)", "متعلم",
                "تختلف عن Retention: تلك عودة إلى التطبيق في اليوم المحدد أو بعده، وهذه تعلّم فعلي داخل نافذة ثابتة لكل الدفعات.", "2026-12-19")
            {
                Compute = s => IntelFunnel.LearningRetention(s.Data, s.Learners, n, s.Period.To < s.Data.Now ? s.Period.To : s.Data.Now) is var r
                    ? new(r.Rate, r.Of) : new(null, 0),
            });
        }

        foreach (var skill in IntelMetrics.Skills)
        {
            var w = IntelMetrics.Wire(skill).ToLowerInvariant();
            var name = skill.ToString();
            SkillSummary S(IntelScope s) => IntelMetrics.SkillSummaryFor(s, skill);

            list.Add(new($"{w}.difficulty", $"{name} · مؤشر الصعوبة", w, "num", false,
                "إشارة استكشافية من ٠ إلى ١٠٠ للتمارين الرسمية المفتوحة خلال الفترة.",
                "مجموع أوزان الخطأ الأول والإعادة والانسحاب وتجاوز زمن الإجابة المعتاد. تظهر الأوزان في صفحة الصعوبة.",
                "analytics_events + skill_sessions", "محاولة مقيّمة",
                "يُحجب المؤشر عند نقص العينة. لا يثبت سبب التعثّر.", "2026-12-21")
            {
                Compute = s =>
                {
                    var row = IntelDifficulty.Build(s, new()).Skills.FirstOrDefault(r => r.Skill == skill.ToWire());
                    return new(row?.Index, row?.Attempts ?? 0);
                },
            });

            list.Add(new($"{w}.first_attempt_accuracy", $"{name}: دقة المحاولة الأولى", w, "pct", true,
                "أسئلة أُجيب عنها صحيحًا من أول محاولة.",
                "من عناصر التمارين التي لها نتيجة أولى معروفة: نسبة FirstAttemptCorrect.",
                "session_items", "سؤال", null, Revised)
            { Compute = s => { var x = S(s); return new(x.FirstAttemptAccuracy, x.Questions); } });

            list.Add(new($"{w}.overall_accuracy", $"{name}: الدقة الإجمالية", w, "pct", true,
                "الإجابات الصحيحة من كل الإجابات.",
                "الأسئلة التي انتهت بإجابة صحيحة على مجموع المحاولات (للسؤال إجابة صحيحة واحدة على الأكثر، هي الأخيرة).",
                "session_items", "محاولة",
                "قبل ADR-148 كان كل سؤال أُغلق يُعد صحيحًا، ومنه سؤال الفهم الذي أُجيب خطأ، فكان الرقم أعلى من الواقع. جملة كتابة استنفدت آخر محاولة تُعد غير صحيحة.", StudentFigures)
            { Compute = s => { var x = S(s); return new(x.OverallAccuracy, x.Attempts); } });

            list.Add(new($"{w}.pass_rate", $"{name}: Pass Rate", w, "pct", true,
                "الكلمات التي اجتازت المهارة من كل الكلمات التي حُسم أمرها.",
                "SkillPassed / (SkillPassed + SkillFailed) داخل الفترة. نجاح سؤال ≠ اجتياز المهارة: هذا قرار المهارة للكلمة.",
                "word_events", "قرار", null, Revised)
            { Compute = s => { var x = S(s); return new(x.PassRate, x.Passed + x.Failed); } });

            list.Add(new($"{w}.abandonment_rate", $"{name}: الانسحاب", w, "pct", false,
                "تمارين بدأت ولم تكتمل.",
                "(session_abandoned + تمارين مفتوحة أقدم من AbandonAfterHours) / التمارين التي فُتحت، دون التدريب الحر.",
                "skill_sessions, analytics_events", "تمرين",
                "قبل ADR-125 كان الانسحاب يحذف التمرين دون أثر.", Revised)
            { Compute = s => { var x = S(s); return new(x.AbandonmentRate, x.Started); } });

            list.Add(new($"{w}.retry_rate", $"{name}: إعادة المحاولة", w, "pct", false,
                "أسئلة احتاجت أكثر من محاولة.",
                "عناصر بمحاولات > 1 على العناصر التي أُجيب عنها.",
                "session_items", "سؤال", null, Revised)
            { Compute = s => { var x = S(s); return new(x.RetryRate, x.Questions); } });

            list.Add(new($"{w}.median_answer_ms", $"{name}: زمن الإجابة (وسيط)", w, "ms", false,
                "الوقت من ظهور السؤال حتى إرسال الإجابة.",
                "وسيط المدة (elapsedMs) في skill_attempt_submitted داخل الفترة.",
                "analytics_events", "إجابة",
                "يُرسل فقط من إصدارات التطبيق التي تقيس elapsedMs.", Revised)
            {
                Compute = s =>
                {
                    var n = s.Events.Count(e => e.Skill == skill && s.Period.Contains(e.OccurredAt) && e.DurationMs is not null
                        && e.Name == AnalyticsEventNames.SkillAttemptSubmitted);
                    return new(S(s).MedianAnswerMs, n);
                },
            });
        }

        return list;
    }

    private static MeasureValue Count(IntelScope s, string name)
    {
        var n = s.EventsIn(name).Count();
        return new(n, n);
    }

    private static bool ActiveIn(IntelScope s, Guid userId) =>
        s.Data.ActiveDaysOf(userId).Any(d => s.Period.Contains(s.Data.StartOf(d)));

    /// <summary>A reminder opening that the same learner followed with a lesson.</summary>
    public static bool ConvertedAfter(IntelScope s, AnalyticsEvent opened) =>
        s.Data.SessionsOf(opened.UserId).Any(x =>
            x.StartedAt >= opened.OccurredAt
            && x.StartedAt - opened.OccurredAt <= TimeSpan.FromMinutes(s.Data.Options.NotificationConversionMinutes));

    /// <summary>One metric over one population and window.</summary>
    public static MeasureValue Measure(IntelDataset data, string key, DateOnly from, DateOnly to, string? segment, string? level = null)
    {
        var def = Find(key);
        if (def is null) return new(null, 0);
        var scope = new IntelScope(data, new IntelFilter(
            From: from.ToString("yyyy-MM-dd"), To: to.ToString("yyyy-MM-dd"), Segment: segment, Level: level));
        return def.Compute(scope);
    }
}
