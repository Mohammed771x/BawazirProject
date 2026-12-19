using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using WordOs.Api.Missions;
using WordOs.Application.Abstractions;
using WordOs.Domain.Missions;

namespace WordOs.Api.Endpoints;

/// <summary>
/// The learner's day (ADR-145, ADR-146). The rules are in
/// <see cref="DailyMissionService"/>.
/// </summary>
/// <remarks>
/// Starting a duty is not here: it is <c>POST /api/sessions/{skill}/start</c>,
/// as it always was, and the mission notices. Answers to a mission's questions
/// go to <c>/api/weekly-review/{id}/answer</c>, whose engine asks them.
/// </remarks>
public static class DailyMissionEndpoints
{
    public sealed record ReinforcementRequest([property: Required, MaxLength(24)] string Mode);

    public sealed record FilmProgressRequest([property: Required, MaxLength(16)] string Stage);

    public static IEndpointRouteBuilder MapDailyMissionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/daily-mission").WithTags("DailyMission").RequireAuthorization();

        group.MapGet("", async (ClaimsPrincipal me, DailyMissionService missions, CancellationToken ct) =>
            me.UserId() is { } id ? Results.Ok(await missions.GetAsync(id, ct)) : Results.Unauthorized());

        // The two that spend model tokens carry the tight budget.
        group.MapPost("/reinforcement", ReinforceAsync).RequireRateLimiting(RateLimitPolicies.Expensive);
        group.MapPost("/film", async (ClaimsPrincipal me, DailyMissionService missions, CancellationToken ct) =>
                me.UserId() is { } id ? await missions.RequestFilmAsync(id, ct) : Results.Unauthorized())
            .RequireRateLimiting(RateLimitPolicies.Expensive);

        group.MapGet("/film", async (ClaimsPrincipal me, DailyMissionService missions, CancellationToken ct) =>
            me.UserId() is { } id ? await missions.FilmAsync(id, ct) : Results.Unauthorized());
        group.MapPost("/film/progress", FilmProgressAsync);
        group.MapPost("/film/review", async (ClaimsPrincipal me, DailyMissionService missions, CancellationToken ct) =>
            me.UserId() is { } id ? await missions.StartFilmReviewAsync(id, ct) : Results.Unauthorized());

        return app;
    }

    private static async Task<IResult> ReinforceAsync(
        ReinforcementRequest request, ClaimsPrincipal me, DailyMissionService missions, IAiContentService ai,
        CancellationToken ct)
    {
        if (!MiniValidator.TryValidate(request, out var errors)) return Results.ValidationProblem(errors);
        if (me.UserId() is not { } id) return Results.Unauthorized();

        ReinforcementMode? mode = request.Mode switch
        {
            "MULTIPLE_CHOICE" => ReinforcementMode.MultipleChoice,
            "READING" => ReinforcementMode.Reading,
            "LISTENING" => ReinforcementMode.Listening,
            _ => null,
        };
        return mode is null
            ? Problems.BadRequest("INVALID_MODE", "Unknown way of reviewing.")
            : await missions.StartReinforcementAsync(id, mode.Value, ai, ct);
    }

    private static async Task<IResult> FilmProgressAsync(
        FilmProgressRequest request, ClaimsPrincipal me, DailyMissionService missions, CancellationToken ct)
    {
        if (!MiniValidator.TryValidate(request, out var errors)) return Results.ValidationProblem(errors);
        if (me.UserId() is not { } id) return Results.Unauthorized();

        return request.Stage is "OPENED" or "WATCHED"
            ? await missions.FilmProgressAsync(id, request.Stage == "WATCHED", ct)
            : Problems.BadRequest("INVALID_STAGE", "Unknown stage.");
    }
}
