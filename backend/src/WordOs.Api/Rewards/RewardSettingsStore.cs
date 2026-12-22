using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using WordOs.Api.Missions;
using WordOs.Domain.Missions;
using WordOs.Domain.Rewards;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Rewards;

/// <summary>
/// The reward settings as they stand now (rule R3): the code's defaults under
/// what the Owner saved in the admin site.
/// </summary>
/// <remarks>
/// The same table and the same way as the Daily Mission's settings, read per
/// request, so a switch turned off is off for the next learner who looks.
/// </remarks>
public sealed class RewardSettingsStore(WordOsDbContext db, ILogger<RewardSettingsStore> logger)
{
    public const string Key = "rewards";

    public static JsonSerializerOptions Json => DailyMissionSettingsStore.Json;

    private RewardSettings? _current;

    public Task<ProductSetting?> SavedAsync(CancellationToken ct) =>
        db.ProductSettings.FirstOrDefaultAsync(s => s.Key == Key, ct);

    public async Task<RewardSettings> GetAsync(CancellationToken ct)
    {
        if (_current is not null) return _current;
        var saved = await db.ProductSettings.AsNoTracking()
            .Where(s => s.Key == Key).Select(s => s.ValueJson).FirstOrDefaultAsync(ct);
        return _current = saved is null ? new RewardSettings() : Overlay(saved);
    }

    private RewardSettings Overlay(string json)
    {
        try
        {
            var defaults = new RewardSettings();
            var merged = JsonSerializer.SerializeToNode(defaults, Json)!.AsObject();
            if (JsonNode.Parse(json) is JsonObject saved)
                foreach (var (name, value) in saved) merged[name] = value?.DeepClone();
            var settings = merged.Deserialize<RewardSettings>(Json)!;
            // A kind of learning added to the code after the Owner last saved.
            if (settings.Xp is not null)
                settings = settings with { Xp = [.. settings.Xp, .. defaults.Xp.ExceptBy(settings.Xp.Select(r => r.Reason), r => r.Reason)] };
            if (settings.Problems() is not { Count: > 0 } problems) return settings;
            logger.LogError("Saved reward settings are not valid ({Fields}); rewards are paused.", string.Join(", ", problems.Keys));
        }
        catch (JsonException e)
        {
            logger.LogError(e, "Saved reward settings could not be read; rewards are paused.");
        }
        // Not the defaults: those could switch back on, and pay for, something
        // the Owner had switched off. What is owed is credited once it is fixed.
        return new RewardSettings { Enabled = false };
    }

    public async Task SaveAsync(RewardSettings settings, Guid by, DateTimeOffset now, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(settings, Json);
        if (await SavedAsync(ct) is { } row) row.Replace(json, by, now);
        else db.ProductSettings.Add(ProductSetting.Create(Key, json, by, now));
        _current = settings;
        await db.SaveChangesAsync(ct);
    }
}
