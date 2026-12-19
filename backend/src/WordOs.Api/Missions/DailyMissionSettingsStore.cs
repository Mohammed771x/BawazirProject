using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using WordOs.Domain.Missions;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Missions;

/// <summary>
/// The Daily Mission's settings as they stand now (rule R3).
/// </summary>
/// <remarks>
/// The code's defaults, under the deployment's <c>DailyMission</c> section,
/// under what the Owner saved. Read per request — one row by primary key — so a
/// change in the admin site applies to the next thing that happens, on every
/// instance, without a restart.
/// </remarks>
public sealed class DailyMissionSettingsStore(WordOsDbContext db, IConfiguration configuration)
{
    public const string Key = "daily_mission";

    /// <summary>Enums as the rest of the API writes them: <c>MULTIPLE_CHOICE</c>.</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper, allowIntegerValues: false) },
    };

    private DailyMissionSettings? _current;

    /// <summary>What applies when the Owner has changed nothing.</summary>
    public DailyMissionSettings Deployed =>
        configuration.GetSection(DailyMissionSettings.SectionName).Get<DailyMissionSettings>()
        ?? new DailyMissionSettings();

    public Task<ProductSetting?> SavedAsync(CancellationToken ct) =>
        db.ProductSettings.FirstOrDefaultAsync(s => s.Key == Key, ct);

    public async Task<DailyMissionSettings> GetAsync(CancellationToken ct)
    {
        if (_current is not null) return _current;
        var saved = await db.ProductSettings.AsNoTracking()
            .Where(s => s.Key == Key).Select(s => s.ValueJson).FirstOrDefaultAsync(ct);
        return _current = saved is null ? Deployed : Overlay(saved);
    }

    /// <summary>
    /// The saved document over the deployed values, so a setting added to the
    /// code after the Owner last saved still has its default.
    /// </summary>
    internal DailyMissionSettings Overlay(string json)
    {
        var deployed = Deployed;
        try
        {
            var merged = JsonSerializer.SerializeToNode(deployed, Json)!.AsObject();
            if (JsonNode.Parse(json) is JsonObject saved)
                foreach (var (name, value) in saved) merged[name] = value?.DeepClone();
            var settings = merged.Deserialize<DailyMissionSettings>(Json)!;
            return settings.Problems().Count == 0 ? settings : deployed;
        }
        catch (JsonException)
        {
            // A document this build cannot read must not take the mission down.
            return deployed;
        }
    }

    public async Task SaveAsync(DailyMissionSettings settings, Guid by, DateTimeOffset now, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(settings, Json);
        if (await SavedAsync(ct) is { } row) row.Replace(json, by, now);
        else db.ProductSettings.Add(ProductSetting.Create(Key, json, by, now));
        _current = settings;
        await db.SaveChangesAsync(ct);
    }
}
