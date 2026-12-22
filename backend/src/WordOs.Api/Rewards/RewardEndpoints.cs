using System.Security.Claims;
using WordOs.Api.Endpoints;

namespace WordOs.Api.Rewards;

/// <summary>My WordOS Journey (ADR-151). Scoped to the token, like everything a learner reads.</summary>
/// <remarks>
/// Two calls, and neither can ask for a reward: one reads the page, crediting
/// whatever the learner's records prove, and one says a celebration was shown.
/// </remarks>
public static class RewardEndpoints
{
    public sealed record SeenRequest(DateTimeOffset AsOf);

    public static IEndpointRouteBuilder MapRewardEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/journey").WithTags("Journey").RequireAuthorization();
        group.MapGet("", async (ClaimsPrincipal me, RewardService rewards, CancellationToken ct) =>
            me.UserId() is { } id && await rewards.ReadAsync(id, ct) is { } page ? Results.Ok(page) : Results.Unauthorized());
        group.MapPost("/seen", async (SeenRequest request, ClaimsPrincipal me, RewardService rewards, CancellationToken ct) =>
        {
            if (me.UserId() is not { } id) return Results.Unauthorized();
            await rewards.SeenAsync(id, request.AsOf, ct);
            return Results.NoContent();
        });
        return app;
    }
}
