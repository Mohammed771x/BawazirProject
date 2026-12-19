using Microsoft.EntityFrameworkCore;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Words;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Admin;

/// <param name="Status"><c>ok</c>, <c>info</c> (expected, worth seeing), <c>warn</c> (history or an old build; handled) or <c>fail</c> (should be impossible).</param>
public sealed record EventCheck(string Key, string Label, string Status, int Count, string Meaning, IReadOnlyList<string> Examples);

/// <summary>One figure as it was counted before ADR-143, and as it is now.</summary>
public sealed record TrackingComparison(string Key, string Label, string Format, double Before, double After, double PrevBefore, double PrevAfter, string Why);

/// <summary>
/// Whether the event log can be believed, and what changed when its
/// definitions were standardised (ADR-143).
/// </summary>
/// <remarks>
/// Each check is a property the log should have, stated so that a count of
/// zero is good news. The unique index, the closed list of names and the
/// foreign key make several of them impossible to fail; they are checked
/// anyway, because a check nobody can see fail is a comment.
/// </remarks>
public static class EventValidation
{
    public static async Task<object> RunAsync(WordOsDbContext db, IntelScope scope, object period, CancellationToken ct)
    {
        var data = scope.Data;
        var p = scope.Period;
        var events = scope.Events.Where(e => p.Contains(e.OccurredAt)).ToList();
        var checks = new List<EventCheck>();

        void Check(string key, string label, string bad, string meaning, IEnumerable<string> found)
        {
            var list = found.ToList();
            checks.Add(new(key, label, list.Count == 0 ? "ok" : bad, list.Count, meaning, list.Distinct().Take(5).ToList()));
        }

        static string Ref(AnalyticsEvent e) => $"{e.Name} #{e.Id}";

        // ── Identity ─────────────────────────────────────────────────────────
        Check("duplicate_event_ids", "معرّفات أحداث مكررة", "fail", "يمنعها فهرس فريد على EventId.",
            (await db.AnalyticsEvents.AsNoTracking().GroupBy(e => e.EventId).Where(g => g.Count() > 1)
                .Select(g => g.Key).Take(100).ToListAsync(ct)).Select(id => id.ToString()));

        Check("repeated_attempts", "الإجابة نفسها مسجلة أكثر من مرة", "warn",
            "نفس التمرين والكلمة ورقم المحاولة والوقت. ممنوعة منذ ADR-143؛ ما قبله تاريخ.",
            events.Where(e => e.Name == AnalyticsEventNames.SkillAttemptSubmitted && e.SessionId is not null)
                .GroupBy(e => (e.SessionId, e.WordId, e.Attempt, e.OccurredAt)).SelectMany(g => g.Skip(1)).Select(Ref));

        Check("missing_user", "أحداث دون مستخدم", "fail", "يمنعها المفتاح الأجنبي على UserId.",
            (await db.AnalyticsEvents.AsNoTracking().Where(e => !db.Users.Any(u => u.Id == e.UserId))
                .Select(e => e.Id).Take(100).ToListAsync(ct)).Select(id => $"#{id}"));

        Check("missing_app_session", "أحداث من الهاتف دون جلسة تطبيق", "warn",
            "كل حدث يرسله الهاتف يحمل session_id.",
            events.Where(e => e.Source == AnalyticsSource.Client && e.AppSessionId is null).Select(Ref));

        Check("missing_required", "أحداث تنقصها معرّفات مطلوبة", "fail",
            "حدث يحتاج جلسة تعلم أو كلمة أو مهارة ولا يحملها (قاموس الأحداث يحدد المطلوب لكل حدث).",
            events.Where(e => (e.SessionId is null && AnalyticsEventNames.NeedLearningSession.Contains(e.Name))
                              || (e.WordId is null && AnalyticsEventNames.NeedWord.Contains(e.Name))
                              || (e.Skill is null && AnalyticsEventNames.NeedSkill.Contains(e.Name))).Select(Ref));

        var skills = await db.Database.SqlQuery<string>(
            $"""SELECT DISTINCT "Skill" AS "Value" FROM analytics_events WHERE "Skill" IS NOT NULL""").ToListAsync(ct);
        Check("invalid_skills", "أسماء مهارات غير معروفة", "fail", "المهارات خمس، والاسم قيمة من قائمة مغلقة.",
            skills.Where(s => !Enum.GetNames<SkillType>().Contains(s)));

        Check("unknown_names", "أسماء أحداث خارج القاموس", "fail", "قائمة الأسماء مغلقة.",
            events.Where(e => !AnalyticsEventNames.IsKnown(e.Name)).Select(e => e.Name));

        // ── Repetition ───────────────────────────────────────────────────────
        var echoes = scope.Learners.SelectMany(u => data.UsageOf(u.Id).EchoedOpens)
            .Where(e => p.Contains(e.OccurredAt)).ToList();
        Check("echoed_opens", "فتح مكرر دون مغادرة التطبيق", "warn",
            "app_open جديد والتطبيق لم ينتقل إلى الخلفية. لا يُعد في أي لوحة. المصدر إصدارات ما قبل ADR-143.",
            echoes.Select(Ref));

        Check("repeated_activation", "كلمة دخلت Active أكثر من مرة", "fail",
            "التفعيل يحدث مرة واحدة في عمر الكلمة.",
            scope.Words.Where(w => w.Events.Count(e => e.Type == WordEventType.EnteredActive) > 1).Select(w => w.Text)
                .Concat(scope.Events.Where(e => e.Name == AnalyticsEventNames.WordActivated)
                    .GroupBy(e => e.WordId).Where(g => g.Count() > 1).Select(g => $"word {g.Key}")));

        // ── Order ────────────────────────────────────────────────────────────
        var started = scope.Events.Where(e => e.Name == AnalyticsEventNames.LearningSessionStarted && e.SessionId is not null)
            .GroupBy(e => e.SessionId!.Value).ToDictionary(g => g.Key, g => g.Min(e => e.OccurredAt));
        Check("ended_without_start", "جلسة تعلم انتهت دون أن تبدأ", "fail", "كل نهاية تسبقها بداية للجلسة نفسها.",
            events.Where(e => e.Name == AnalyticsEventNames.LearningSessionEnded
                              && (!started.TryGetValue(e.SessionId ?? Guid.Empty, out var at) || at > e.OccurredAt)).Select(Ref));

        var answered = scope.Events.Where(e => e.Name is AnalyticsEventNames.SkillAttemptSubmitted or AnalyticsEventNames.ReviewAnswered
                or AnalyticsEventNames.SupplementalReviewItemAnswered)
            .Select(e => e.SessionId).OfType<Guid>().ToHashSet();
        Check("session_without_activity", "جلسة تعلم دون إجابة", "fail",
            "لا تُسجل جلسة تعلم إلا عند أول إجابة. الجلسات المستعادة من قبل تسجيل المحاولات مستثناة لأن إجاباتها محفوظة مع التمرين.",
            events.Where(e => e.Name == AnalyticsEventNames.LearningSessionStarted && !answered.Contains(e.SessionId ?? Guid.Empty)
                              && IntelMetrics.Prop<bool?>(e, "backfilled") != true).Select(Ref));

        Check("decision_before_word", "نتيجة مهارة قبل إضافة الكلمة", "fail", "لا تُجتاز مهارة لكلمة لم تُضف بعد.",
            events.Where(e => e.Name is AnalyticsEventNames.SkillPassed or AnalyticsEventNames.SkillFailed
                              && data.WordById(e.WordId) is { } w && w.AddedAt > e.OccurredAt).Select(Ref));

        var required = data.Config.SkillsOrder.Count;
        Check("activated_early", "كلمة فُعّلت قبل اجتياز كل المهارات", "fail", $"التفعيل يتطلب {required} مهارات مجتازة.",
            scope.Words.Where(w => w.Events.FirstOrDefault(e => e.Type == WordEventType.EnteredActive) is { } a && p.Contains(a.CreatedAt)
                                   && w.Events.Where(e => e.Type == WordEventType.SkillPassed && e.CreatedAt <= a.CreatedAt)
                                       .Select(e => e.Skill).Distinct().Count() < required).Select(w => w.Text));

        Check("from_the_future", "أحداث وقتها بعد وصولها", "warn", "ساعة هاتف متقدمة بأكثر من دقيقة.",
            events.Where(e => e.OccurredAt - e.ReceivedAt > TimeSpan.FromMinutes(1)).Select(Ref));

        // ── Durations ────────────────────────────────────────────────────────
        Check("negative_durations", "مدد سالبة", "fail", "تُرفض عند الكتابة.",
            events.Where(e => e.DurationMs < 0).Select(Ref));

        Check("background_in_duration", "وقت تمرين احتسب الخلفية", "warn",
            "screen_left من إصدارات كانت ساعتها تستمر والتطبيق في الخلفية. يُطرح الفرق عند الحساب.",
            events.Where(e => e.Name == AnalyticsEventNames.ScreenLeft && e.DurationMs is { } ms && ms - data.ScreenMs(e) > 1000).Select(Ref));

        // ── The log against the tables it reports on ─────────────────────────
        var decisions = scope.Words.SelectMany(w => w.Events).Where(e => p.Contains(e.CreatedAt)).ToList();
        void Reconcile(string name, string label, int truth, string source) =>
            checks.Add(Gap(name, label, events.Count(e => e.Name == name), truth, source));

        Reconcile(AnalyticsEventNames.WordAdded, "word_added يطابق جدول الكلمات", decisions.Count(e => e.Type == WordEventType.Added), "word_events");
        Reconcile(AnalyticsEventNames.SkillPassed, "skill_passed يطابق سجل الكلمات", decisions.Count(e => e.Type == WordEventType.SkillPassed), "word_events");
        Reconcile(AnalyticsEventNames.SkillFailed, "skill_failed يطابق سجل الكلمات", decisions.Count(e => e.Type == WordEventType.SkillFailed), "word_events");
        Reconcile(AnalyticsEventNames.WordActivated, "word_activated يطابق سجل الكلمات", decisions.Count(e => e.Type == WordEventType.EnteredActive), "word_events");

        // ── Worth knowing ────────────────────────────────────────────────────
        Check("opened_not_answered", "تمارين فُتحت ولم يُجب فيها عن شيء", "info",
            "ليست خطأ: فتح التمرين ليس تعلمًا، ولذلك لا تُعد ضمن جلسات التعلم.",
            events.Where(e => e.Name == AnalyticsEventNames.PracticeStarted && !started.ContainsKey(e.SessionId ?? Guid.Empty)).Select(Ref));

        return new
        {
            period,
            sessionTimeoutMinutes = data.Options.SessionTimeoutMinutes,
            events = events.Count,
            checks,
            comparison = Compare(scope),
            // Where the repeats come from: an old build shows up here until
            // the last phone carrying it updates.
            echoesByVersion = echoes.GroupBy(e => (e.AppVersion, e.Platform))
                .Select(g => new { version = g.Key.AppVersion, platform = g.Key.Platform, count = g.Count(), users = g.Select(e => e.UserId).Distinct().Count() })
                .OrderByDescending(x => x.count).ToList(),
            echoesByUser = echoes.GroupBy(e => e.UserId).OrderByDescending(g => g.Count()).Take(10)
                .Select(g => new { id = g.Key, name = data.LearnerById(g.Key)?.DisplayName, count = g.Count() }).ToList(),
        };
    }

    private static EventCheck Gap(string key, string label, int logged, int truth, string source) =>
        new($"matches_{key}", label, logged == truth ? "ok" : "fail", Math.Abs(logged - truth),
            $"السجل {logged}، والمصدر ({source}) {truth}.", []);

    /// <summary>The same two periods, counted the old way and the new.</summary>
    public static IReadOnlyList<TrackingComparison> Compare(IntelScope scope)
    {
        var data = scope.Data;

        (double Opens, double AppSessions, double AppMinutes, double Sessions, double Minutes) Before(bool prev)
        {
            var p = scope.Period;
            var events = scope.Events.Where(e => prev ? p.PrevContains(e.OccurredAt) : p.Contains(e.OccurredAt)).ToList();
            var exercises = scope.SessionsIn(previous: prev).ToList();
            var screen = scope.Events.Where(e => e.Name == AnalyticsEventNames.ScreenLeft && e.SessionId is not null)
                .ToLookup(e => e.SessionId!.Value);
            return (
                events.Count(e => e.Name == AnalyticsEventNames.AppOpen),
                events.Where(e => e.Source == AnalyticsSource.Client).Select(e => e.AppSessionId).OfType<string>().Distinct().Count(),
                events.Where(e => e.Name == AnalyticsEventNames.AppBackground).Sum(e => (double)(e.DurationMs ?? 0)) / 60_000,
                exercises.Count(s => !s.IsPractice),
                exercises.Sum(s => screen[s.Id].Sum(e => (double)(e.DurationMs ?? 0)) is > 0 and var ms ? ms : data.DurationMs(s) ?? 0) / 60_000);
        }

        var was = Before(false);
        var wasPrev = Before(true);
        var app = scope.AppUse();
        var appPrev = scope.AppUse(previous: true);

        return
        [
            new("app_opens", "مرات فتح التطبيق", "int", was.Opens, app.Opens, wasPrev.Opens, appPrev.Opens,
                "كان كل صف app_open يُعد، وكانت الإصدارات القديمة ترسله كلما استعاد التطبيق التركيز."),
            new("app_sessions", "جلسات التطبيق", "int", was.AppSessions, app.Sessions, wasPrev.AppSessions, appPrev.Sessions,
                $"كان كل معرّف جلسة يُعد، وكل فتح يصنع معرّفًا. الآن زيارة واحدة حتى يمر {data.Options.SessionTimeoutMinutes} دقيقة بلا نشاط."),
            new("app_minutes", "وقت التطبيق (دقائق)", "num", Math.Round(was.AppMinutes, 1), Math.Round(app.OnScreenMs / 60_000, 1),
                Math.Round(wasPrev.AppMinutes, 1), Math.Round(appPrev.OnScreenMs / 60_000, 1),
                "كان كل فتح مكرر يصفّر ساعة الوقت، فيُحسب ما بعده فقط."),
            new("sessions", "جلسات التعلم", "int", was.Sessions, scope.LearningIn().Count(), wasPrev.Sessions, scope.LearningIn(previous: true).Count(),
                "كان كل تمرين فُتح يُعد، ولا يُعد المنسحب منه لأن صفه يُحذف. الآن ما أُجيب فيه عن شيء، مع المراجعات والمنسحب منها."),
            new("learning_minutes", "وقت التعلم (دقائق)", "num", Math.Round(was.Minutes, 1), Math.Round(IntelMetrics.LearningMinutes(scope), 1),
                Math.Round(wasPrev.Minutes, 1), Math.Round(IntelMetrics.LearningMinutes(scope, previous: true), 1),
                "كان يشمل وقت الخلفية والتدريب الحر وتمارين لم يُجب فيها، ويُسقط وقت التمارين المنسحب منها."),
        ];
    }
}
