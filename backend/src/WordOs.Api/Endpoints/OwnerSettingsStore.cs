using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using WordOs.Api.Admin;
using WordOs.Domain.Common;
using WordOs.Domain.Missions;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Endpoints;

/// <summary>
/// One group of settings the Owner edits, as it stands now (rule R3).
/// </summary>
/// <remarks>
/// The code's defaults, under the deployment's configuration section, under
/// what the Owner saved. Read per request — one row by primary key — so a
/// change in the admin site applies to the next thing that happens, on every
/// instance, without a restart.
/// </remarks>
/// <param name="key">Its row in <c>product_settings</c>.</param>
/// <param name="section">Its section of the deployment's configuration.</param>
public abstract class OwnerSettingsStore<T>(
    WordOsDbContext db, IConfiguration configuration, string key, string section)
    where T : class, IOwnerSettings, new()
{
    /// <summary>Enums as the rest of the API writes them: <c>MULTIPLE_CHOICE</c>.</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper, allowIntegerValues: false) },
    };

    private T? _current;

    /// <summary>What applies when the Owner has changed nothing.</summary>
    public T Deployed => configuration.GetSection(section).Get<T>() ?? new T();

    public Task<ProductSetting?> SavedAsync(CancellationToken ct) =>
        db.ProductSettings.FirstOrDefaultAsync(s => s.Key == key, ct);

    public async Task<T> GetAsync(CancellationToken ct)
    {
        if (_current is not null) return _current;
        var saved = await db.ProductSettings.AsNoTracking()
            .Where(s => s.Key == key).Select(s => s.ValueJson).FirstOrDefaultAsync(ct);
        return _current = saved is null ? Deployed : Overlay(saved);
    }

    /// <summary>
    /// The saved document over the deployed values, so a setting added to the
    /// code after the Owner last saved still has its default.
    /// </summary>
    internal T Overlay(string json)
    {
        var deployed = Deployed;
        try
        {
            var merged = JsonSerializer.SerializeToNode(deployed, Json)!.AsObject();
            if (JsonNode.Parse(json) is JsonObject saved)
                foreach (var (name, value) in saved) merged[name] = value?.DeepClone();
            var settings = merged.Deserialize<T>(Json)!;
            return settings.Problems().Count == 0 ? settings : deployed;
        }
        catch (JsonException)
        {
            // A document this build cannot read must not take the feature down.
            return deployed;
        }
    }

    public async Task SaveAsync(T settings, Guid by, DateTimeOffset now, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(settings, Json);
        if (await SavedAsync(ct) is { } row) row.Replace(json, by, now);
        else db.ProductSettings.Add(ProductSetting.Create(key, json, by, now));
        _current = settings;
        await db.SaveChangesAsync(ct);
    }

    // ── The admin site's half ────────────────────────────────────────────────

    public async Task<IResult> ViewAsync(ClaimsPrincipal principal, CancellationToken ct) => Results.Json(new
    {
        settings = await GetAsync(ct),
        defaults = Deployed,
        updatedAt = (await SavedAsync(ct))?.UpdatedAt,
        canEdit = principal.IsOwner(),
    }, Json);

    /// <summary>
    /// Replaces the settings whole. Owner only: they decide what every learner
    /// is shown tomorrow.
    /// </summary>
    /// <param name="audit">The name this change is recorded under.</param>
    public async Task<IResult> ReplaceAsync(
        JsonElement body, ClaimsPrincipal principal, HttpContext http, string audit, TimeProvider clock,
        CancellationToken ct)
    {
        if (!principal.IsOwner())
            return Problems.Forbidden("FORBIDDEN", "Only the owner may change these settings.");

        T? wanted;
        try
        {
            wanted = body.Deserialize<T>(Json);
        }
        catch (JsonException)
        {
            wanted = null;
        }
        if (wanted is null) return Problems.BadRequest("INVALID_SETTINGS", "The settings could not be read.");
        if (wanted.Problems() is { Count: > 0 } problems)
            return Results.ValidationProblem(problems.ToDictionary());

        var before = JsonSerializer.SerializeToNode(await GetAsync(ct), Json)!.AsObject();
        var after = JsonSerializer.SerializeToNode(wanted, Json)!.AsObject();
        await SaveAsync(wanted, principal.UserId()!.Value, clock.GetUtcNow(), ct);

        var changed = after.Where(x => !JsonNode.DeepEquals(x.Value, before[x.Key])).Select(x => x.Key);
        await AdminIntelEndpoints.AuditAsync(db, principal, http, configuration, clock, audit, key, string.Join(", ", changed));
        return await ViewAsync(principal, ct);
    }
}
