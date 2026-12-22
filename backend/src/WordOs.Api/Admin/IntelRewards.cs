using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WordOs.Api.Endpoints;
using WordOs.Api.Rewards;
using WordOs.Domain.Common;
using WordOs.Domain.Rewards;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Admin;

/// <summary>The reward system, measured (ADR-151). None of it is an input to a learning figure.</summary>
public static class IntelRewards
{
    private const string Late =
        "تُحسب المكافآت حين يفتح المتعلم تطبيقًا فيه «رحلتي». من لم يفتحه بعد لا يظهر هنا، وإن كان قد استحقها.";

    private static MeasureDef Def(
        string key, string label, string format, string definition, string formula, string source, string unit,
        Func<IntelScope, MeasureValue> compute, bool additive = false) =>
        new(key, label, "rewards", format, true, definition, formula, source, unit, Late, "2026-12-22")
        {
            Compute = compute, Additive = additive,
        };

    private static MeasureValue Holding(IntelScope s, Func<RewardProfile, bool> has)
    {
        var n = s.Data.RewardProfiles.Count(p => s.Ids.Contains(p.UserId) && has(p));
        var all = s.Learners.Count();
        return new(IntelMetrics.Ratio(n, all), all);
    }

    public static readonly IReadOnlyList<MeasureDef> Measures =
    [
        Def("achievements_unlocked", "إنجازات فُتحت", "int", "الإنجازات التي استحقها المتعلمون داخل الفترة.",
            "صفوف user_achievements التي UnlockedAt فيها داخل الفترة. UnlockedAt هو وقت التعلّم الذي استحقها، لا وقت إظهارها.",
            "user_achievements", "إنجاز",
            s => { var n = s.Data.Achievements.Count(a => s.Ids.Contains(a.UserId) && s.Period.Contains(a.UnlockedAt)); return new(n, n); }, additive: true),
        Def("xp_awarded", "نقاط مُنحت", "int", "مجموع نقاط XP على ما تعلّمه المتعلمون داخل الفترة.",
            "مجموع Points في xp_transactions التي OccurredAt فيها داخل الفترة.", "xp_transactions", "منحة",
            s => { var x = s.Data.Xp.Where(t => s.Ids.Contains(t.UserId) && s.Period.Contains(t.OccurredAt)).ToList(); return new(x.Sum(t => t.Points), x.Count); }, additive: true),
        Def("shield_learners", "متعلمون لديهم درع", "pct", "نسبة من وصل إلى أي درع حتى الآن.",
            "متعلمون لهم Shield في reward_profiles / كل المتعلمين في الشريحة. الحالة الآن، لا داخل الفترة.", "reward_profiles", "متعلم",
            s => Holding(s, p => p.Shield is not null)),
        Def("achievement_learners", "متعلمون لديهم إنجاز", "pct", "نسبة من فتح إنجازًا واحدًا على الأقل حتى الآن.",
            "متعلمون لهم صف في user_achievements / كل المتعلمين في الشريحة. الحالة الآن، لا داخل الفترة.", "user_achievements", "متعلم",
            s =>
            {
                var n = s.Data.Achievements.Where(a => s.Ids.Contains(a.UserId)).Select(a => a.UserId).Distinct().Count();
                var all = s.Learners.Count();
                return new(IntelMetrics.Ratio(n, all), all);
            }),
    ];

    public static object Page(
        IntelScope scope, IntelScope previous, object period, RewardSettings settings, IReadOnlyList<AchievementDefinition> definitions)
    {
        var profiles = scope.Data.RewardProfiles.Where(p => scope.Ids.Contains(p.UserId)).ToList();
        var unlocked = scope.Data.Achievements.Where(a => scope.Ids.Contains(a.UserId)).ToList();
        var xp = scope.Data.Xp.Where(x => scope.Ids.Contains(x.UserId) && scope.Period.Contains(x.OccurredAt)).ToList();

        object Ranks(RewardRank[] ranks, Func<RewardProfile, string?> at) => ranks.Select(r => new
        {
            r.Key, name = r.NameAr, r.Color, r.Active, learners = profiles.Count(p => at(p) == r.Key),
        });
        return new
        {
            period,
            kpis = Measures.Select(m => new Kpi(m.Key, m.Label, m.Compute(scope).Value, m.Compute(previous).Value, m.Format,
                $"{m.Definition} {m.Limitation}".Trim())),
            learners = scope.Learners.Count(),
            started = profiles.Count,
            shields = Ranks(settings.Shields, p => p.Shield),
            avatars = Ranks(settings.AvatarStages, p => p.AvatarStage),
            xpByReason = Enum.GetValues<XpReason>().Select(r => new
            {
                reason = r.ToWire(), points = xp.Where(x => x.Reason == r).Sum(x => x.Points), count = xp.Count(x => x.Reason == r),
            }),
            achievements = definitions.Select(a => new
            {
                a.Key, category = a.Category.ToWire(), metric = a.Metric.ToWire(), a.Threshold, a.TitleAr, a.TitleEn,
                a.DescriptionAr, a.DescriptionEn, a.Xp, a.Active, a.SortOrder, a.StartsOn, a.EndsOn,
                holders = unlocked.Count(u => u.AchievementKey == a.Key),
                unlockedInPeriod = unlocked.Count(u => u.AchievementKey == a.Key && scope.Period.Contains(u.UnlockedAt)),
            }),
        };
    }
}

/// <summary>The rewards page, its switches and its achievements.</summary>
public static class AdminRewardEndpoints
{
    public static IEndpointRouteBuilder MapAdminRewardEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/intel/rewards").WithTags("Admin Intelligence")
            .RequireAuthorization(Policies.AdminArea);
        group.MapGet("", PageAsync);
        group.MapGet("/settings", async (ClaimsPrincipal principal, RewardSettingsStore store, CancellationToken ct) =>
            AdminIntelEndpoints.Deny(principal) ?? Results.Json(await ViewAsync(store, principal.IsOwner(), ct), RewardSettingsStore.Json));
        group.MapPut("/settings", SaveAsync);
        group.MapPut("/achievements/{key}", SaveAchievementAsync);
        return app;
    }

    private static async Task<IResult> PageAsync(
        HttpRequest http, ClaimsPrincipal principal, WordOsDbContext db, WordOsConfiguration config, RewardSettingsStore store,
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
        var definitions = await db.AchievementDefinitions.AsNoTracking().OrderBy(a => a.SortOrder).ThenBy(a => a.Key).ToListAsync(ct);
        return Results.Ok(IntelRewards.Page(scope, previous, AdminIntelEndpoints.PeriodOf(scope), await store.GetAsync(ct), definitions));
    }

    private static async Task<object> ViewAsync(RewardSettingsStore store, bool canEdit, CancellationToken ct) => new
    {
        settings = await store.GetAsync(ct),
        defaults = new RewardSettings(),
        updatedAt = (await store.SavedAsync(ct))?.UpdatedAt,
        canEdit,
        metrics = Enum.GetValues<RewardMetric>(),
        categories = Enum.GetValues<AchievementCategory>(),
    };

    /// <summary>
    /// Replaces the settings whole. Owner only. Takes effect the next time a
    /// learner's page is read, and takes nothing back from anyone.
    /// </summary>
    private static async Task<IResult> SaveAsync(
        JsonElement body, ClaimsPrincipal principal, HttpContext http, WordOsDbContext db, RewardSettingsStore store,
        IConfiguration configuration, TimeProvider clock, CancellationToken ct)
    {
        if (!principal.IsOwner()) return Problems.Forbidden("FORBIDDEN", "Only the owner may change these settings.");
        if (Read<RewardSettings>(body) is not { } wanted)
            return Problems.BadRequest("INVALID_SETTINGS", "The settings could not be read.");
        if (wanted.Problems() is { Count: > 0 } problems) return Results.ValidationProblem(problems.ToDictionary());

        var before = JsonSerializer.SerializeToNode(await store.GetAsync(ct), RewardSettingsStore.Json)!.AsObject();
        var after = JsonSerializer.SerializeToNode(wanted, RewardSettingsStore.Json)!.AsObject();
        await store.SaveAsync(wanted, principal.UserId()!.Value, clock.GetUtcNow(), ct);
        await AdminIntelEndpoints.AuditAsync(db, principal, http, configuration, clock, "settings.rewards", RewardSettingsStore.Key,
            string.Join(", ", after.Where(x => !JsonNode.DeepEquals(x.Value, before[x.Key])).Select(x => x.Key)));
        return Results.Json(await ViewAsync(store, true, ct), RewardSettingsStore.Json);
    }

    /// <summary>Adds an achievement or rewrites one. There is no delete: a learner may hold it, so it is switched off.</summary>
    private static async Task<IResult> SaveAchievementAsync(
        string key, JsonElement body, ClaimsPrincipal principal, HttpContext http, WordOsDbContext db,
        IConfiguration configuration, TimeProvider clock, CancellationToken ct)
    {
        if (!principal.IsOwner()) return Problems.Forbidden("FORBIDDEN", "Only the owner may change achievements.");
        if (!RewardSettings.IsKey(key))
            return Problems.BadRequest("INVALID_KEY", "A key is capital letters, digits and underscores, starting with a letter.");
        if (Read<AchievementDefinition.Content>(body) is not { } wanted)
            return Problems.BadRequest("INVALID_ACHIEVEMENT", "The achievement could not be read.");
        if (wanted.Problems() is { Count: > 0 } problems) return Results.ValidationProblem(problems.ToDictionary());

        var (by, now) = (principal.UserId()!.Value, clock.GetUtcNow());
        var known = await db.AchievementDefinitions.FirstOrDefaultAsync(a => a.Key == key, ct);
        if (known is null) db.AchievementDefinitions.Add(AchievementDefinition.Create(key, wanted, by, now));
        else known.Replace(wanted, by, now);
        await db.SaveChangesAsync(ct);
        await AdminIntelEndpoints.AuditAsync(db, principal, http, configuration, clock,
            known is null ? "achievement.add" : "achievement.edit", key, wanted.Active ? "active" : "inactive");
        return Results.NoContent();
    }

    private static T? Read<T>(JsonElement body) where T : class
    {
        try
        {
            return body.Deserialize<T>(RewardSettingsStore.Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
