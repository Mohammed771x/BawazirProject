using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using WordOs.Api.Endpoints;
using WordOs.Api.Missions;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Missions;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Admin;

/// <summary>
/// The Daily Mission, measured (ADR-145) — and apart from the five skills.
/// </summary>
/// <remarks>
/// Every figure here is in the metric dictionary (<see cref="IntelMeasures"/>),
/// so a decision may name one and Settings prints how it is computed. None of
/// them is an input to a skill, level or retention figure, and none of those
/// counts anything a mission did that the pipeline did not record itself.
/// </remarks>
public static class IntelMissions
{
    private const string Area = "missions";
    private const string Since = "2026-12-19";

    // ── Populations ──────────────────────────────────────────────────────────

    private static IEnumerable<DailyMission> MissionsIn(IntelScope s, MissionType? type = null) =>
        s.Data.Missions.Where(m => s.Ids.Contains(m.UserId) && s.Period.Contains(m.CreatedAt)
                                   && (type is null || m.MissionType == type));

    /// <summary>
    /// Days with a verdict: finished, or over. Today's unfinished mission is
    /// neither a success nor a failure yet.
    /// </summary>
    private static IEnumerable<DailyMission> Decided(IntelScope s, MissionType? type = null)
    {
        var today = s.Data.Day(s.Data.Now);
        return MissionsIn(s, type).Where(m => m.Status == MissionStatus.Completed || m.MissionDate < today);
    }

    private static bool IsFilmRound(IntelScope s, SupplementalReviewSession r) =>
        s.Data.MissionById(r.DailyMissionId)?.MissionType == MissionType.WeeklyFilm;

    private static List<SupplementalReviewSession> RoundsIn(IntelScope s, bool film = false) =>
        s.Data.Rounds.Where(r => s.Ids.Contains(r.UserId) && s.Period.Contains(r.StartedAt) && IsFilmRound(s, r) == film).ToList();

    private static MeasureValue Share(int part, int whole) => new(IntelMetrics.Ratio(part, whole), whole);

    private static MeasureValue RoundAccuracy(IntelScope s, WordState state)
    {
        var rounds = RoundsIn(s).Select(r => r.Id).ToHashSet();
        var first = s.Data.RoundAnswers.Where(a => a.AttemptNumber == 1 && a.OriginalWordState == state
                                                   && rounds.Contains(a.ReviewSessionId)).ToList();
        return Share(first.Count(a => a.IsCorrect), first.Count);
    }

    private static MeasureValue Chose(IntelScope s, ReinforcementMode mode)
    {
        var n = s.EventsIn(AnalyticsEventNames.ReinforcementOptionSelected)
            .Where(e => IntelMetrics.Prop<string>(e, "mode") == mode.ToWire())
            .Select(e => IntelMetrics.Prop<string>(e, "missionId")).Distinct().Count();
        return new(n, n);
    }

    /// <summary>The first time each word was asked about afresh after being reinforced.</summary>
    private static MeasureValue ImprovedAfter(IntelScope s)
    {
        var sessions = s.Sessions.Where(x => !x.IsPractice && x.IsComplete)
            .SelectMany(x => x.Items.Where(i => i.WordId is not null && i.FirstAttemptCorrect is not null)
                .Select(i => (Word: i.WordId!.Value, At: x.CompletedAt ?? x.StartedAt, Right: i.FirstAttemptCorrect == true)));
        var reviews = s.Reviews.SelectMany(r => r.Items)
            .Where(i => i.WordId is not null && i.FirstAttemptCorrect is not null && i.AnsweredAt is not null)
            .Select(i => (Word: i.WordId!.Value, At: i.AnsweredAt!.Value, Right: i.FirstAttemptCorrect == true));
        var asked = sessions.Concat(reviews).ToLookup(x => x.Word);

        var after = s.Data.Reinforcements
            .Where(h => s.Ids.Contains(h.UserId) && h.SourceType != ReinforcementSource.WeeklyFilm && s.Period.Contains(h.PresentedAt))
            .GroupBy(h => h.WordId).Select(g => g.OrderBy(h => h.PresentedAt).First())
            // A day later at least: the round that reinforced it is not evidence about itself.
            .Select(h => asked[h.WordId].Where(x => x.At - h.PresentedAt > TimeSpan.FromHours(20)).OrderBy(x => x.At).ToList())
            .Where(x => x.Count > 0).ToList();
        return Share(after.Count(x => x[0].Right), after.Count);
    }

    private static MeasureValue RepeatsAvoided(IntelScope s)
    {
        var cooling = 0;
        var avoided = 0;
        foreach (var m in MissionsIn(s, MissionType.SupplementalVocabularyReview))
        {
            var chosen = m.Items.Where(i => i.ItemType == MissionItemType.ReinforcementWord).Select(i => i.WordId).ToHashSet();
            foreach (var word in s.Data.ReinforcementsOf(m.UserId)
                         .Where(h => h.DailyMissionId != m.Id && h.PresentedAt < m.CreatedAt && h.CooldownUntil > m.CreatedAt)
                         .Select(h => h.WordId).Distinct())
            {
                cooling++;
                if (!chosen.Contains(word)) avoided++;
            }
        }
        return Share(avoided, cooling);
    }

    private static MeasureValue Returned(IntelScope s)
    {
        var today = s.Data.Day(s.Data.Now);
        var started = s.Data.Missions.Where(m => m.StartedAt is not null)
            .Select(m => (m.UserId, m.MissionDate)).ToHashSet();
        var days = MissionsIn(s).Where(m => m.StartedAt is not null && m.MissionDate < today).ToList();
        return Share(days.Count(m => started.Contains((m.UserId, m.MissionDate.AddDays(1)))), days.Count);
    }

    // ── The dictionary ───────────────────────────────────────────────────────

    private static MeasureDef Def(
        string key, string label, string format, string definition, string formula, string source, string unit,
        Func<IntelScope, MeasureValue> compute, string? limitation = null, bool additive = false) =>
        new(key, label, Area, format, true, definition, formula, source, unit, limitation, Since)
        {
            Compute = compute, Additive = additive,
        };

    public static readonly IReadOnlyList<MeasureDef> Measures =
    [
        Def("missions_generated", "مهام أُنشئت", "int", "أيام أُعدّت لها مهمة.",
            "عدد صفوف daily_missions المنشأة داخل الفترة — واحدة لكل متعلم لكل يوم محلي. يوم بلا واجبات ولا كلمات صعبة لا تُنشأ له مهمة.",
            "daily_missions", "مهمة", s => { var n = MissionsIn(s).Count(); return new(n, n); }, additive: true),

        Def("mission_completion_rate", "إكمال المهمة اليومية", "pct", "المهام التي اكتملت من المهام التي حُسم يومها.",
            "Completed / (Completed + مهام انتهى يومها). مهمة اليوم غير المكتملة لا تُحسب بعد.",
            "daily_missions", "مهمة",
            s => { var d = Decided(s).ToList(); return Share(d.Count(m => m.Status == MissionStatus.Completed), d.Count); }),

        Def("mission_items_completed", "متوسط الأنشطة المكتملة", "num", "كم عنصرًا يُكمل المتعلم في مهمة اليوم.",
            "متوسط CompletedItems للمهام التي بدأها أصحابها داخل الفترة.", "daily_missions", "مهمة",
            s =>
            {
                var m = MissionsIn(s).Where(x => x.StartedAt is not null).ToList();
                return new(m.Count == 0 ? null : Math.Round(m.Average(x => x.CompletedItems), 1), m.Count);
            }),

        Def("mission_duration_ms", "مدة المهمة (وسيط)", "ms", "من بدء المهمة حتى اكتمالها.",
            "وسيط (CompletedAt − StartedAt) للمهام المكتملة داخل الفترة.", "daily_missions", "مهمة",
            s =>
            {
                var t = MissionsIn(s).Where(m => m is { CompletedAt: not null, StartedAt: not null })
                    .Select(m => (m.CompletedAt!.Value - m.StartedAt!.Value).TotalMilliseconds).ToList();
                return new(IntelMetrics.Median(t), t.Count);
            },
            "وقت الساعة لا وقت العمل: من بدأ صباحًا وأكمل مساءً تُحسب له الساعات بينهما."),

        Def("mission_return_rate", "العودة لمهمة اليوم التالي", "pct", "من بدأ مهمة يوم ثم بدأ مهمة اليوم الذي يليه.",
            "من المهام التي بدأت داخل الفترة وانتهى يومها: نسبة ما بدأ صاحبه مهمة في اليوم التالي مباشرة.", "daily_missions", "مهمة", Returned),

        Def("core_duties_completion", "إكمال واجبات المهارات", "pct", "واجبات المهارات التي أنجزها المتعلم في يومها.",
            "عناصر SkillDuty المكتملة على كل عناصر SkillDuty غير الملغاة، في المهام التي حُسم يومها. الإنجاز = حكم المسار الرسمي على الكلمة في ذلك اليوم، ناجحة أو لا.",
            "daily_mission_items, word_skill_states", "واجب",
            s =>
            {
                var i = Decided(s, MissionType.CoreSkillDuties).SelectMany(m => m.Items)
                    .Where(x => x.ItemType == MissionItemType.SkillDuty && x.Status != MissionItemStatus.Cancelled).ToList();
                return Share(i.Count(x => x.Status == MissionItemStatus.Completed), i.Count);
            }),

        Def("supplemental_completion", "إكمال مراجعة التدعيم", "pct", "جولات الاختيار من متعدد التي اكتملت.",
            "الجولات المكتملة / الجولات التي بدأت داخل الفترة، دون أسئلة الفيلم.", "supplemental_review_sessions", "جولة",
            s => { var r = RoundsIn(s); return Share(r.Count(x => x.Status == SupplementalReviewStatus.Completed), r.Count); }),

        Def("supplemental_accuracy", "دقة مراجعة التدعيم", "pct", "كلمات التدعيم التي تذكرها المتعلم من أول محاولة.",
            "CorrectAnswers / (CorrectAnswers + IncorrectAnswers) لجولات التدعيم داخل الفترة.", "supplemental_review_sessions", "كلمة",
            s => { var r = RoundsIn(s); var ok = r.Sum(x => x.CorrectAnswers); return Share(ok, ok + r.Sum(x => x.IncorrectAnswers)); },
            "كلمات اختيرت لأنها صعبة: انخفاضها عن دقة المهارات متوقع."),

        Def("supplemental_accuracy_active", "دقة التدعيم: كلمات Active", "pct", "الدقة من أول محاولة لكلمات كانت Active.",
            "إجابات AttemptNumber = 1 التي OriginalWordState فيها Active.", "supplemental_review_items", "كلمة",
            s => RoundAccuracy(s, WordState.Active)),

        Def("supplemental_accuracy_learning", "دقة التدعيم: كلمات قيد التعلم", "pct", "الدقة من أول محاولة لكلمات كانت قيد التعلم.",
            "إجابات AttemptNumber = 1 التي OriginalWordState فيها Learning.", "supplemental_review_items", "كلمة",
            s => RoundAccuracy(s, WordState.Learning)),

        Def("difficult_words_improved", "تحسن الكلمات الصعبة", "pct", "كلمات دُعّمت ثم أُجيب عنها صحيحة عند أول سؤال لاحق.",
            "لكل كلمة دُعّمت داخل الفترة: أول سؤال عنها بعد 20 ساعة على الأقل، في تمرين رسمي أو أي مراجعة. النسبة = الصحيح من أول محاولة.",
            "word_reinforcement_history, session_items, weekly_review_items", "كلمة", ImprovedAfter,
            "لا توجد مجموعة مقارنة: هذه نتيجة بعد التدعيم، لا أثر التدعيم."),

        Def("reinforcement_multiple_choice", "اختيار «اختبر ذاكرتك»", "int", "مهام اختار فيها المتعلم الاختيار من متعدد.",
            "مهام مختلفة لها حدث vocabulary_reinforcement_option_selected بهذه الطريقة.", "analytics_events", "مهمة",
            s => Chose(s, ReinforcementMode.MultipleChoice), additive: true),
        Def("reinforcement_reading", "اختيار «اقرأ كلماتك»", "int", "مهام اختار فيها المتعلم القراءة.",
            "مهام مختلفة لها حدث vocabulary_reinforcement_option_selected بهذه الطريقة.", "analytics_events", "مهمة",
            s => Chose(s, ReinforcementMode.Reading), additive: true),
        Def("reinforcement_listening", "اختيار «استمع إلى كلماتك»", "int", "مهام اختار فيها المتعلم الاستماع.",
            "مهام مختلفة لها حدث vocabulary_reinforcement_option_selected بهذه الطريقة.", "analytics_events", "مهمة",
            s => Chose(s, ReinforcementMode.Listening), additive: true),

        Def("difficult_words_reinforced", "كلمات صعبة دُعّمت", "int", "كلمات مختلفة عُرضت في التدعيم.",
            "WordId المختلفة في word_reinforcement_history داخل الفترة، دون الفيلم. العرض الفعلي يُحسب، لا الاختيار.",
            "word_reinforcement_history", "كلمة",
            s =>
            {
                var n = s.Data.Reinforcements.Where(h => s.Ids.Contains(h.UserId) && h.SourceType != ReinforcementSource.WeeklyFilm
                                                         && s.Period.Contains(h.PresentedAt)).Select(h => h.WordId).Distinct().Count();
                return new(n, n);
            }),

        Def("repeats_avoided", "تجنب التكرار", "pct", "كلمات روجعت حديثًا ولم تُعَد في المهمة التالية.",
            "لكل مهمة تدعيم: الكلمات التي كانت في فترة التهدئة لحظة إنشائها. النسبة = ما لم يُختر منها.",
            "daily_mission_items, word_reinforcement_history", "كلمة", RepeatsAvoided,
            "أقل من 100% يعني أن منع التكرار أُوقف من الإعدادات."),

        Def("film_engagement", "مشاهدة فيلم الأسبوع", "pct", "أفلام شوهدت إلى نهايتها من الأفلام الجاهزة.",
            "WatchedAt غير فارغ / الأفلام الجاهزة المنشأة داخل الفترة.", "weekly_films", "فيلم",
            s =>
            {
                var f = FilmsIn(s).Where(x => x.Status == FilmStatus.Ready).ToList();
                return Share(f.Count(x => x.WatchedAt is not null), f.Count);
            }),

        Def("film_review_completion", "إكمال أسئلة الفيلم", "pct", "من أكمل الأسئلة بعد مشاهدة الفيلم.",
            "أفلام اكتملت جولة أسئلتها / أفلام شوهدت داخل الفترة.", "weekly_films, supplemental_review_sessions", "فيلم",
            s =>
            {
                var watched = FilmsIn(s).Where(x => x.WatchedAt is not null).Select(x => x.Id).ToHashSet();
                var done = s.Data.Missions.Where(m => m.FilmId is { } f && watched.Contains(f)
                        && s.Data.Rounds.Any(r => r.DailyMissionId == m.Id && r.Status == SupplementalReviewStatus.Completed))
                    .Select(m => m.FilmId).Distinct().Count();
                return Share(done, watched.Count);
            }),
    ];

    private static IEnumerable<IntelDataset.FilmRow> FilmsIn(IntelScope s) =>
        s.Data.Films.Where(f => s.Ids.Contains(f.UserId) && s.Period.Contains(f.CreatedAt));

    // ── The page ─────────────────────────────────────────────────────────────

    private static readonly IReadOnlyDictionary<MissionType, string> TypeLabels = new Dictionary<MissionType, string>
    {
        [MissionType.CoreSkillDuties] = "واجبات المهارات",
        [MissionType.SupplementalVocabularyReview] = "تدعيم الكلمات الصعبة",
        [MissionType.WeeklyFilm] = "فيلم الأسبوع",
    };

    public static object Page(IntelScope scope, IntelScope previous, object period)
    {
        var data = scope.Data;
        var missions = MissionsIn(scope).ToList();
        var films = FilmsIn(scope).ToList();

        var trend = new List<object>();
        for (var d = data.Day(scope.Period.From); d <= data.Day(scope.Period.To.AddTicks(-1)); d = d.AddDays(1))
        {
            var day = d;
            var on = missions.Where(m => data.Day(m.CreatedAt) == day).ToList();
            trend.Add(new
            {
                date = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                generated = on.Count,
                started = on.Count(m => m.StartedAt is not null),
                completed = on.Count(m => m.Status == MissionStatus.Completed),
            });
        }

        var words = scope.Words.ToDictionary(w => w.Id);
        return new
        {
            period,
            kpis = Measures.Select(m => new Kpi(m.Key, m.Label,
                m.Compute(scope).Value, m.Compute(previous).Value, m.Format, $"{m.Definition} {m.Limitation}".Trim())),
            byType = Enum.GetValues<MissionType>().Select(t =>
            {
                var of = missions.Where(m => m.MissionType == t).ToList();
                var decided = Decided(scope, t).ToList();
                return new
                {
                    type = t.ToWire(), label = TypeLabels[t], generated = of.Count,
                    started = of.Count(m => m.StartedAt is not null),
                    completed = of.Count(m => m.Status == MissionStatus.Completed),
                    completionRate = IntelMetrics.Ratio(decided.Count(m => m.Status == MissionStatus.Completed), decided.Count),
                };
            }),
            modes = Enum.GetValues<ReinforcementMode>().Select(m => new { mode = m.ToWire(), count = (int)(Chose(scope, m).Value ?? 0) }),
            trend,
            hardest = data.Reinforcements
                .Where(h => scope.Period.Contains(h.PresentedAt) && h.SourceType != ReinforcementSource.WeeklyFilm && words.ContainsKey(h.WordId))
                .GroupBy(h => (words[h.WordId].Text, words[h.WordId].Meaning))
                .Select(g => new
                {
                    text = g.Key.Text, meaning = g.Key.Meaning, times = g.Count(),
                    learners = g.Select(h => h.UserId).Distinct().Count(),
                    wrong = g.Count(h => h.FirstAnswerCorrect == false),
                })
                .OrderByDescending(w => w.wrong).ThenByDescending(w => w.times).Take(12),
            films = new
            {
                made = films.Count(f => f.Status == FilmStatus.Ready),
                failed = films.Count(f => f.Status == FilmStatus.Failed),
                wordsUsed = IntelMetrics.Ratio(films.Sum(f => f.Used), films.Where(f => f.Status == FilmStatus.Ready).Sum(f => f.Words)),
                tokens = films.Sum(f => f.Tokens),
                models = films.Where(f => f.Model.Length > 0).GroupBy(f => f.Model).Select(g => new { model = g.Key, count = g.Count() }),
            },
        };
    }
}

/// <summary>The mission page and its settings (ADR-145).</summary>
public static class AdminMissionEndpoints
{
    public static IEndpointRouteBuilder MapAdminMissionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/intel/missions").WithTags("Admin Intelligence")
            .RequireAuthorization(Policies.AdminArea);
        group.MapGet("", PageAsync);
        group.MapGet("/settings", SettingsAsync);
        group.MapPut("/settings", SaveAsync);
        return app;
    }

    private static async Task<IResult> PageAsync(
        HttpRequest http, ClaimsPrincipal principal, WordOsDbContext db, WordOsConfiguration config,
        IOptions<AdminIntelOptions> options, TimeProvider clock, CancellationToken ct)
    {
        if (AdminIntelEndpoints.Deny(principal) is { } denied) return denied;
        var data = await AdminIntelEndpoints.LoadAsync(db, config, options, clock, ct);
        var filter = AdminIntelEndpoints.FilterFrom(http);
        var scope = new IntelScope(data, filter);
        var previous = new IntelScope(data, filter with
        {
            Days = null,
            From = data.Day(scope.Period.PrevFrom).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            To = data.Day(scope.Period.PrevTo.AddTicks(-1)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        });
        return Results.Ok(IntelMissions.Page(scope, previous, AdminIntelEndpoints.PeriodOf(scope)));
    }

    private static async Task<IResult> SettingsAsync(
        ClaimsPrincipal principal, DailyMissionSettingsStore store, CancellationToken ct) =>
        AdminIntelEndpoints.Deny(principal) ?? Results.Json(
            await ViewAsync(store, principal.IsOwner(), ct), DailyMissionSettingsStore.Json);

    private static async Task<object> ViewAsync(DailyMissionSettingsStore store, bool canEdit, CancellationToken ct) => new
    {
        settings = await store.GetAsync(ct),
        defaults = store.Deployed,
        updatedAt = (await store.SavedAsync(ct))?.UpdatedAt,
        canEdit,
    };

    /// <summary>
    /// Replaces the settings whole. Owner only: they decide what every learner
    /// is shown tomorrow morning.
    /// </summary>
    /// <remarks>
    /// Nothing is recomputed. Missions already made keep the words they were
    /// made with, and the pipeline reads none of this.
    /// </remarks>
    private static async Task<IResult> SaveAsync(
        JsonElement body, ClaimsPrincipal principal, HttpContext http, WordOsDbContext db, DailyMissionSettingsStore store,
        IConfiguration configuration, TimeProvider clock, CancellationToken ct)
    {
        if (!principal.IsOwner())
            return Problems.Forbidden("FORBIDDEN", "Only the owner may change these settings.");

        DailyMissionSettings? wanted;
        try
        {
            wanted = body.Deserialize<DailyMissionSettings>(DailyMissionSettingsStore.Json);
        }
        catch (JsonException)
        {
            return Problems.BadRequest("INVALID_SETTINGS", "The settings could not be read.");
        }
        if (wanted is null) return Problems.BadRequest("INVALID_SETTINGS", "The settings could not be read.");
        if (wanted.Problems() is { Count: > 0 } problems)
            return Results.ValidationProblem(problems.ToDictionary());

        var before = JsonSerializer.SerializeToNode(await store.GetAsync(ct), DailyMissionSettingsStore.Json)!.AsObject();
        var after = JsonSerializer.SerializeToNode(wanted, DailyMissionSettingsStore.Json)!.AsObject();
        await store.SaveAsync(wanted, principal.UserId()!.Value, clock.GetUtcNow(), ct);

        var changed = after.Where(x => !JsonNode.DeepEquals(x.Value, before[x.Key])).Select(x => x.Key);
        await AdminIntelEndpoints.AuditAsync(db, principal, http, configuration, clock,
            "settings.missions", DailyMissionSettingsStore.Key, string.Join(", ", changed));

        return Results.Json(await ViewAsync(store, true, ct), DailyMissionSettingsStore.Json);
    }
}
