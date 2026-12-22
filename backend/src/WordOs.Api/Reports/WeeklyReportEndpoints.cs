using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WordOs.Api.Endpoints;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Reports;

public static class WeeklyReportEndpoints
{
    public static IEndpointRouteBuilder MapWeeklyReports(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/weekly-reports").WithTags("Weekly reports").RequireAuthorization();
        group.MapGet("", ListAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapPost("/{id:guid}/view", ViewAsync);
        app.MapGet("/api/admin/weekly-reports", MetricsAsync).RequireAuthorization(Policies.OwnerOnly);
        return app;
    }

    private static async Task<IResult> ListAsync(ClaimsPrincipal principal, WordOsDbContext db, CancellationToken ct)
    {
        if (principal.UserId() is not { } user) return Results.Unauthorized();
        var reports = await db.WeeklyReports.Where(r => r.UserId == user).OrderByDescending(r => r.WeekEnd)
            .Select(r => new { r.Id, r.WeekStart, r.WeekEnd, r.LearningDays, r.TotalWordsActivated, r.ViewedAt })
            .ToListAsync(ct);
        return Results.Ok(new { reports });
    }

    private static async Task<IResult> GetAsync(Guid id, ClaimsPrincipal principal, WordOsDbContext db, CancellationToken ct)
    {
        if (principal.UserId() is not { } user) return Results.Unauthorized();
        var report = await db.WeeklyReports.AsNoTracking().SingleOrDefaultAsync(r => r.UserId == user && r.Id == id, ct);
        if (report == null) return Results.NotFound();
        return Results.Ok(new
        {
            report.Id, report.WeekStart, report.WeekEnd, report.GeneratedAt, report.ViewedAt,
            snapshot = JsonSerializer.Deserialize<JsonElement>(report.ReportDataJson),
        });
    }

    // Acknowledged after display, never on prefetch. Two devices cannot move the first view.
    private static async Task<IResult> ViewAsync(Guid id, ClaimsPrincipal principal, WordOsDbContext db,
        TimeProvider clock, CancellationToken ct)
    {
        if (principal.UserId() is not { } user) return Results.Unauthorized();
        var rows = db.WeeklyReports.Where(r => r.UserId == user && r.Id == id);
        var now = clock.GetUtcNow();
        var visit = RequestOrigin.Current?.AppSessionId;
        var changed = await rows.Where(r => r.ViewedAt == null).ExecuteUpdateAsync(update => update
            .SetProperty(r => r.ViewedAt, now).SetProperty(r => r.ViewedSessionId, visit), ct);
        return changed > 0 || await rows.AnyAsync(ct) ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> MetricsAsync(DateOnly? weekEnd, ClaimsPrincipal principal, WordOsDbContext db,
        TimeProvider clock, IOptions<WeeklyReportOptions> settings, CancellationToken ct)
    {
        if (!principal.IsInRole(nameof(UserRole.Owner))) return Results.Forbid();
        var days = settings.Value.ReturnWindowDays;
        var cutoff = clock.GetUtcNow().AddDays(-days);
        var reports = db.WeeklyReports.AsNoTracking();
        if (weekEnd.HasValue) reports = reports.Where(r => r.WeekEnd == weekEnd.Value);
        var counts = await reports.GroupBy(r => 1).Select(g => new
        {
            Generated = g.Count(), Viewed = g.Count(r => r.ViewedAt != null), Goals = g.Count(r => r.GoalMet),
            Eligible = g.Count(r => r.ViewedAt <= cutoff),
        }).SingleOrDefaultAsync(ct);
        var returned = await reports.CountAsync(r => r.ViewedAt <= cutoff && db.AnalyticsEvents.Any(e =>
            e.UserId == r.UserId && e.Name == AnalyticsEventNames.AppOpen && e.OccurredAt > r.ViewedAt
            && e.OccurredAt <= r.ViewedAt!.Value.AddDays(days)
            && (r.ViewedSessionId == null || e.AppSessionId != null && e.AppSessionId != r.ViewedSessionId)), ct);
        var generated = counts?.Generated ?? 0;
        var viewed = counts?.Viewed ?? 0;
        return Results.Ok(new
        {
            generated, viewed, viewRate = ReportSnapshot.Share(viewed, generated),
            goalsCompleted = counts?.Goals ?? 0, goalCompletionRate = ReportSnapshot.Share(counts?.Goals ?? 0, generated),
            returnWindowDays = days, returnEligible = counts?.Eligible ?? 0, returned,
            returnRate = ReportSnapshot.Share(returned, counts?.Eligible ?? 0),
        });
    }
}
