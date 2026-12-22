using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WordOs.Api.Endpoints;
using WordOs.Api.Notifications;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Notifications;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Admin;

/// <summary>
/// Notifications, measured by the learning they lead to (ADR-147).
/// </summary>
/// <remarks>
/// <para>Sent → opened → practice started → practice completed. An opening is
/// a step on the way and never the result: a sentence that is opened and
/// followed by nothing has cost a learner's attention and bought nothing.</para>
///
/// <para>Two questions are kept apart. <b>Through it</b>: the learner opened
/// the notification and practice began within the window after — recorded when
/// it happened, by the server. <b>After it</b>: practice began within the
/// window after it was sent, opened or not. The second is the wider net and the
/// weaker claim, since a daily learner would have practised anyway.</para>
/// </remarks>
public static class IntelNotifications
{
    private const string Area = "notifications";
    private const string Since = "2026-12-21";

    // ── One notification, and what became of it ──────────────────────────────

    private sealed record Outcome(
        NotificationLog Log, bool Sent, bool Started, bool Intended, bool Completed, bool StartedAfter, bool CompletedAfter);

    private static List<Outcome> OutcomesIn(IntelScope s, int? hours = null)
    {
        var window = TimeSpan.FromHours(hours ?? s.Data.AttributionHours);
        var films = s.Data.Films.Where(f => f.OpenedAt is not null).ToLookup(f => f.UserId);
        return s.Data.Notifications
            .Where(n => s.Ids.Contains(n.UserId) && s.Period.Contains(n.ScheduledAt))
            .Select(n =>
            {
                var practice = s.Data.PracticeAfter(n.Id).ToList();
                var started = practice.Where(e => e.EventType == NotificationEventType.PracticeStarted
                                                  && e.Timestamp - n.OpenedAt <= window).ToList();
                var ids = started.Select(e => e.SubjectId).ToHashSet();

                var from = n.SentAt ?? n.ScheduledAt;
                var until = from + window;
                var after = s.Data.SessionsOf(n.UserId).Where(x => (x.StartedAt >= from && x.StartedAt <= until)
                                                                      || (x.ResumedAt >= from && x.ResumedAt <= until)).Select(x => x.IsComplete)
                    .Concat(s.Data.ReviewsOf(n.UserId).Where(x => x.StartedAt >= from && x.StartedAt <= until).Select(x => x.IsComplete))
                    .Concat(films[n.UserId].Where(f => f.OpenedAt >= from && f.OpenedAt <= until).Select(f => f.WatchedAt is not null))
                    .ToList();

                var completed = practice.Any(e => e.EventType == NotificationEventType.PracticeCompleted && ids.Contains(e.SubjectId));

                return new Outcome(n,
                    // One whose time has come is sent, whether or not anything
                    // has asked since and written that down.
                    Sent: n.Status != NotificationStatus.Failed,
                    Started: started.Count > 0,
                    Intended: started.Any(IsIntended),
                    Completed: completed,
                    // Whoever practised through it practised after it: the second
                    // figure is never the smaller, whichever clock it is read by.
                    StartedAfter: started.Count > 0 || after.Count > 0,
                    CompletedAfter: completed || after.Any(done => done));
            })
            .ToList();
    }

    private static bool IsIntended(NotificationEvent e)
    {
        if (e.EventProperties is null) return false;
        using var document = JsonDocument.Parse(e.EventProperties);
        return document.RootElement.TryGetProperty("intended", out var v) && v.ValueKind == JsonValueKind.True;
    }

    private static MeasureValue Share(int part, int whole) => new(IntelMetrics.Ratio(part, whole), whole);

    private static MeasureValue ShareOfSent(IntelScope s, Func<Outcome, bool> which)
    {
        var sent = OutcomesIn(s).Where(o => o.Sent).ToList();
        return Share(sent.Count(which), sent.Count);
    }

    private static MeasureValue Learners(IntelScope s, Func<Outcome, bool> which)
    {
        var sent = OutcomesIn(s).Where(o => o.Sent).ToList();
        return new(sent.Where(which).Select(o => o.Log.UserId).Distinct().Count(), sent.Select(o => o.Log.UserId).Distinct().Count());
    }

    /// <summary>Learners who turned them off in the period, of those who received any or turned them off.</summary>
    private static (int Off, int Of) OptOuts(IntelScope s)
    {
        var received = OutcomesIn(s).Where(o => o.Sent).Select(o => o.Log.UserId).ToHashSet();
        // Off and on again within the period is a learner who changed the
        // time, or their mind. The last word is what counts.
        var off = s.EventsIn(AnalyticsEventNames.NotificationsTurnedOff).Concat(s.EventsIn(AnalyticsEventNames.NotificationsTurnedOn))
            .GroupBy(e => e.UserId)
            .Where(g => g.OrderBy(e => e.OccurredAt).ThenBy(e => e.Id).Last().Name == AnalyticsEventNames.NotificationsTurnedOff)
            .Select(g => g.Key).ToHashSet();
        return (off.Count, received.Union(off).Count());
    }

    // ── The dictionary ───────────────────────────────────────────────────────

    private static MeasureDef Def(
        string key, string label, string format, string definition, string formula, string unit,
        Func<IntelScope, MeasureValue> compute, string? limitation = null, bool additive = false, bool up = true) =>
        new(key, label, Area, format, up, definition, formula,
            "notification_logs, notification_events", unit, limitation, Since)
        {
            Compute = compute, Additive = additive,
        };

    private const string FromApp = "من إصدار التطبيق 1.5.0 فصاعدًا.";

    public static readonly IReadOnlyList<MeasureDef> Measures =
    [
        Def("notification_learners_practised", "متعلمون تدربوا بعد إشعار", "int",
            "المقياس الأساسي: متعلمون فتحوا إشعارًا فبدأوا تمرينًا أو مراجعة أو فيلمًا.",
            "عدد المتعلمين الذين لهم PracticeStarted مرتبط بإشعار أُرسل داخل الفترة، ضمن نافذة الإسناد من فتحه.", "متعلم",
            s => Learners(s, o => o.Started), FromApp),

        Def("notification_learners_completed", "متعلمون أكملوا بعد إشعار", "int",
            "متعلمون فتحوا إشعارًا فبدأوا نشاطًا وأكملوه.",
            "عدد المتعلمين الذين لهم PracticeCompleted مرتبط بإشعار أُرسل داخل الفترة.", "متعلم",
            s => Learners(s, o => o.Completed), FromApp),

        Def("notifications_sent", "إشعارات أُرسلت", "int",
            "إشعارات حلّ وقتها وهي على هاتف المتعلم.",
            "صفوف notification_logs التي ScheduledAt فيها داخل الفترة ومضى، ولم تُلغَ ولم يبلّغ الهاتف بفشلها.", "إشعار",
            s => { var n = OutcomesIn(s).Count(o => o.Sent); return new(n, n); },
            "الهاتف يطلقها بنفسه دون اتصال: هاتف مغلق طوال الوقت يُحسب مُرسَلًا إلى أن يبلّغ بغير ذلك.", additive: true),

        Def("notifications_delivered", "إشعارات تأكد وصولها", "int",
            "إشعارات أكد الهاتف أن نظامه أظهرها.",
            "صفوف لها DeliveredAt. يبلّغ الهاتف عند فتح التطبيق بعد وقت الإشعار؛ والمفتوح وصل حتمًا.", "إشعار",
            s => { var x = OutcomesIn(s); return new(x.Count(o => o.Log.DeliveredAt is not null), x.Count(o => o.Sent)); },
            "من لم يعد إلى التطبيق لا يؤكد شيئًا، فالرقم حد أدنى للوصول لا نسبته.", additive: true),

        Def("notification_ctr", "نسبة فتح الإشعار (CTR)", "pct",
            "الإشعارات التي فُتحت من التي أُرسلت.", "لها OpenedAt / المُرسلة.", "إشعار",
            s => ShareOfSent(s, o => o.Log.OpenedAt is not null), "الفتح ليس تعلمًا."),

        Def("notification_to_practice", "إشعار → بدء تمرين", "pct",
            "الإشعارات التي فُتحت وبدأ بعدها نشاط تعلم، من التي أُرسلت.",
            "لها PracticeStarted ضمن نافذة الإسناد من الفتح / المُرسلة.", "إشعار",
            s => ShareOfSent(s, o => o.Started)),

        Def("notification_to_completion", "إشعار → إكمال تمرين", "pct",
            "الإشعارات التي انتهت إلى نشاط مكتمل، من التي أُرسلت.",
            "لها PracticeCompleted / المُرسلة.", "إشعار",
            s => ShareOfSent(s, o => o.Completed)),

        Def("notification_optout_rate", "إيقاف الإشعارات", "pct",
            "متعلمون أوقفوا الإشعارات خلال الفترة، من التطبيق أو من إعدادات الهاتف.",
            "من آخر ما فعلوه في الفترة هو الإيقاف / من وصلهم إشعار أو أوقفوا.", "متعلم",
            s => { var (off, of) = OptOuts(s); return Share(off, of); },
            "الإيقاف من إعدادات الهاتف لا يُعرف إلا حين يُفتح التطبيق بعده.", up: false),
    ];

    // ── The page ─────────────────────────────────────────────────────────────

    public static readonly IReadOnlyDictionary<NotificationType, string> TypeLabels = new Dictionary<NotificationType, string>
    {
        [NotificationType.SkillReady] = "مهارة جاهزة",
        [NotificationType.DailyMission] = "المهمة اليومية",
        [NotificationType.VocabularyReview] = "مراجعة المفردات",
        [NotificationType.WeeklyFilm] = "فيلم الأسبوع",
        [NotificationType.Progress] = "تقدم",
    };

    private static object Figures(IReadOnlyList<Outcome> of)
    {
        var sent = of.Where(o => o.Sent).ToList();
        int N(Func<Outcome, bool> which) => sent.Count(which);
        int People(Func<Outcome, bool> which) => sent.Where(which).Select(o => o.Log.UserId).Distinct().Count();
        return new
        {
            sent = sent.Count,
            delivered = N(o => o.Log.DeliveredAt is not null),
            opened = N(o => o.Log.OpenedAt is not null),
            failed = of.Count(o => !o.Sent),
            started = N(o => o.Started),
            intended = N(o => o.Intended),
            completed = N(o => o.Completed),
            learners = People(_ => true),
            learnersStarted = People(o => o.Started),
            learnersCompleted = People(o => o.Completed),
            learnersStartedAfter = People(o => o.StartedAfter),
            learnersCompletedAfter = People(o => o.CompletedAfter),
            ctr = IntelMetrics.Ratio(N(o => o.Log.OpenedAt is not null), sent.Count),
            toPractice = IntelMetrics.Ratio(N(o => o.Started), sent.Count),
            toCompletion = IntelMetrics.Ratio(N(o => o.Completed), sent.Count),
        };
    }

    /// <param name="hours">The window to read by, when it is not the one in the settings.</param>
    /// <param name="campaigns">Every sentence, including those switched off since.</param>
    public static object Page(
        IntelScope scope, IntelScope previous, Privacy privacy, object period, int? hours,
        IReadOnlyList<NotificationCampaign> campaigns)
    {
        var data = scope.Data;
        var all = OutcomesIn(scope, hours);
        var sent = all.Where(o => o.Sent).ToList();
        var offset = TimeSpan.FromHours(data.Config.ReportingUtcOffsetHours);

        var trend = new List<object>();
        for (var d = data.Day(scope.Period.From); d <= data.Day(scope.Period.To.AddTicks(-1)); d = d.AddDays(1))
        {
            var on = sent.Where(o => data.Day(o.Log.ScheduledAt) == d).ToList();
            trend.Add(new
            {
                date = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                sent = on.Count, opened = on.Count(o => o.Log.OpenedAt is not null), started = on.Count(o => o.Started),
                completed = on.Count(o => o.Completed),
            });
        }

        var preferences = data.NotificationPreferences.Where(p => scope.Ids.Contains(p.UserId)).ToList();
        var (off, asked) = OptOuts(scope);
        var switches = scope.EventsIn(AnalyticsEventNames.NotificationsTurnedOff).ToList();
        var byId = campaigns.ToDictionary(c => c.Id);

        return new
        {
            period,
            windowHours = hours ?? data.AttributionHours,
            kpis = Measures.Select(m => new Kpi(m.Key, m.Label,
                m.Compute(scope).Value, m.Compute(previous).Value, m.Format, $"{m.Definition} {m.Limitation}".Trim())),
            totals = Figures(all),
            byType = Enum.GetValues<NotificationType>().Select(t => new
            {
                type = t.ToWire(), label = TypeLabels[t],
                figures = Figures(all.Where(o => o.Log.NotificationType == t).ToList()),
            }),
            byCampaign = all.Where(o => o.Log.CampaignId is { } id && byId.ContainsKey(id)).GroupBy(o => byId[o.Log.CampaignId!.Value])
                .Select(g => new
                {
                    id = g.Key.Id, name = g.Key.CampaignName, language = g.Key.Language, type = g.Key.NotificationType.ToWire(),
                    title = g.Key.TitleTemplate, isActive = g.Key.IsActive, figures = Figures(g.ToList()),
                })
                .OrderBy(c => c.type).ThenBy(c => c.name).ThenBy(c => c.language),
            byHour = sent.GroupBy(o => o.Log.ScheduledAt.ToOffset(offset).Hour).OrderBy(g => g.Key)
                .Select(g => new { hour = g.Key, figures = Figures(g.ToList()) }),
            trend,
            optOut = new
            {
                turnedOff = off, of = asked, rate = IntelMetrics.Ratio(off, asked),
                offNow = preferences.Count(p => !p.NotificationsEnabled),
                blockedNow = preferences.Count(p => p.NotificationsEnabled && p.SystemPermission == false),
                learners = preferences.Count,
                // What had arrived last when they had had enough.
                lastType = switches.Select(e => IntelMetrics.Prop<string>(e, "lastType")).Where(t => t is not null)
                    .GroupBy(t => t!).Select(g => new
                    {
                        type = g.Key,
                        label = Enum.GetValues<NotificationType>().Where(t => t.ToWire() == g.Key).Select(t => TypeLabels[t]).FirstOrDefault() ?? g.Key,
                        count = g.Count(),
                    }).OrderByDescending(x => x.count),
            },
            preferredTimes = Enum.GetValues<PreferredTime>()
                .Select(t => new { time = t.ToWire(), learners = preferences.Count(p => p.PreferredTime == t) }),
            users = sent.Where(o => o.Log.OpenedAt is not null && !o.Started).GroupBy(o => o.Log.UserId)
                .Where(g => !sent.Any(o => o.Log.UserId == g.Key && o.Started))
                .OrderByDescending(g => g.Count())
                .Select(g => data.LearnerById(g.Key) is { } u
                    ? UserRows.For(data, u, privacy, $"فتح {g.Count()} من الإشعارات دون أن يبدأ نشاطًا بعد أيٍّ منها") : null)
                .OfType<IntelUserRow>().Take(data.Options.MaxListedUsers),
            legacy = LegacyReminders.For(scope, privacy, period),
        };
    }
}

/// <summary>The notifications page, their settings and their sentences (ADR-147).</summary>
public static class AdminNotificationEndpoints
{
    public sealed record CampaignRequest(string? TitleTemplate, string? BodyTemplate, bool IsActive = true);

    public sealed record NewCampaignRequest(
        string? CampaignName, string? Situation, string? Language, string? TitleTemplate, string? BodyTemplate);

    public static IEndpointRouteBuilder MapAdminNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/intel/notifications").WithTags("Admin Intelligence")
            .RequireAuthorization(Policies.AdminArea);
        group.MapGet("", PageAsync);
        group.MapGet("/settings", async (ClaimsPrincipal me, NotificationSettingsStore store, CancellationToken ct) =>
            AdminIntelEndpoints.Deny(me) ?? await store.ViewAsync(me, ct));
        group.MapPut("/settings", (JsonElement body, ClaimsPrincipal me, HttpContext http, NotificationSettingsStore store,
                TimeProvider clock, CancellationToken ct) =>
            store.ReplaceAsync(body, me, http, "settings.notifications", clock, ct));
        group.MapGet("/campaigns", CampaignsAsync);
        group.MapPost("/campaigns", CreateAsync);
        group.MapPut("/campaigns/{id:guid}", EditAsync);
        return app;
    }

    private static async Task<IResult> PageAsync(
        HttpRequest http, ClaimsPrincipal principal, WordOsDbContext db, WordOsConfiguration config,
        IOptions<AdminIntelOptions> options, TimeProvider clock, int? window, CancellationToken ct)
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
        return Results.Ok(IntelNotifications.Page(
            scope, previous, AdminIntelEndpoints.PrivacyFor(principal), AdminIntelEndpoints.PeriodOf(scope),
            window is >= 1 and <= 168 ? window : null,
            await db.NotificationCampaigns.AsNoTracking().ToListAsync(ct)));
    }

    // ── The sentences ────────────────────────────────────────────────────────

    private static async Task<IResult> CampaignsAsync(ClaimsPrincipal principal, WordOsDbContext db, CancellationToken ct) =>
        AdminIntelEndpoints.Deny(principal) ?? Results.Ok(new
        {
            canEdit = principal.IsOwner(),
            maxTitle = NotificationCampaign.MaxTitle,
            maxBody = NotificationCampaign.MaxBody,
            situations = NotificationSituations.All.Select(s => new
            {
                situation = s.Key.ToWire(), type = s.Value.Type.ToWire(), typeLabel = IntelNotifications.TypeLabels[s.Value.Type],
                deepLink = s.Value.DeepLink, variables = s.Value.Variables,
            }),
            campaigns = (await db.NotificationCampaigns.AsNoTracking().ToListAsync(ct))
                .OrderBy(c => c.Situation).ThenBy(c => c.CreatedAt).ThenBy(c => c.CampaignName).ThenBy(c => c.Language).Select(View),
        });

    private static object View(NotificationCampaign c)
    {
        // As a learner would read it, so a sentence is judged as it will look.
        var sample = new NotificationValues(3, SkillType.Listening, ["borrow", "increase", "reliable"]);
        return new
        {
            id = c.Id, campaignName = c.CampaignName, situation = c.Situation.ToWire(), type = c.NotificationType.ToWire(),
            language = c.Language, titleTemplate = c.TitleTemplate, bodyTemplate = c.BodyTemplate, deepLink = c.DeepLink,
            isActive = c.IsActive, createdAt = c.CreatedAt,
            previewTitle = NotificationText.Render(c.TitleTemplate, c.Language, sample),
            previewBody = NotificationText.Render(c.BodyTemplate, c.Language, sample),
        };
    }

    private static Dictionary<string, string[]> ProblemsWith(string? title, string? body, NotificationSituation situation)
    {
        var problems = new Dictionary<string, string[]>();
        if (NotificationText.ProblemWith(title, situation, NotificationCampaign.MaxTitle) is { } t) problems["titleTemplate"] = [t];
        if (NotificationText.ProblemWith(body, situation, NotificationCampaign.MaxBody) is { } b) problems["bodyTemplate"] = [b];
        return problems;
    }

    /// <summary>
    /// Changes a sentence, or stops it. Takes effect as each phone next asks;
    /// what has been sent keeps the words it was sent with.
    /// </summary>
    private static async Task<IResult> EditAsync(
        Guid id, CampaignRequest request, ClaimsPrincipal principal, HttpContext http, WordOsDbContext db,
        IConfiguration configuration, TimeProvider clock, CancellationToken ct)
    {
        if (!principal.IsOwner()) return Problems.Forbidden("FORBIDDEN", "Only the owner may change these.");
        var campaign = await db.NotificationCampaigns.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (campaign is null) return Problems.NotFound("CAMPAIGN_NOT_FOUND", "No such notification.");
        if (ProblemsWith(request.TitleTemplate, request.BodyTemplate, campaign.Situation) is { Count: > 0 } problems)
            return Results.ValidationProblem(problems);

        campaign.Edit(request.TitleTemplate!, request.BodyTemplate!, request.IsActive);
        await db.SaveChangesAsync(ct);
        await AdminIntelEndpoints.AuditAsync(db, principal, http, configuration, clock, "notification.campaign",
            campaign.Id.ToString(), $"{campaign.CampaignName} {campaign.Language} {(campaign.IsActive ? "on" : "off")}");
        return Results.Ok(View(campaign));
    }

    /// <summary>Another way of saying the same thing, to compare with the first.</summary>
    private static async Task<IResult> CreateAsync(
        NewCampaignRequest request, ClaimsPrincipal principal, HttpContext http, WordOsDbContext db,
        IConfiguration configuration, TimeProvider clock, CancellationToken ct)
    {
        if (!principal.IsOwner()) return Problems.Forbidden("FORBIDDEN", "Only the owner may change these.");
        var situation = NotificationSituations.All.Keys.Where(s => s.ToWire() == request.Situation)
            .Select(s => (NotificationSituation?)s).FirstOrDefault();
        if (situation is null) return Problems.BadRequest("INVALID_SITUATION", "Unknown situation.");

        var problems = ProblemsWith(request.TitleTemplate, request.BodyTemplate, situation.Value);
        if (request.CampaignName?.Trim() is not { Length: > 0 and <= 64 } name) problems["campaignName"] = ["1 to 64 characters."];
        else if (await db.NotificationCampaigns.AnyAsync(c => c.CampaignName == name && c.Language == request.Language, ct))
            problems["campaignName"] = ["Already used in this language."];
        if (request.Language is null || !NotificationText.Languages.Contains(request.Language)) problems["language"] = ["ar or en."];
        if (problems.Count > 0) return Results.ValidationProblem(problems);

        var campaign = NotificationCampaign.Create(
            request.CampaignName!, situation.Value, request.Language!, request.TitleTemplate!, request.BodyTemplate!, clock.GetUtcNow());
        db.NotificationCampaigns.Add(campaign);
        await db.SaveChangesAsync(ct);
        await AdminIntelEndpoints.AuditAsync(db, principal, http, configuration, clock, "notification.campaign",
            campaign.Id.ToString(), $"{campaign.CampaignName} {campaign.Language} created");
        return Results.Ok(View(campaign));
    }
}
