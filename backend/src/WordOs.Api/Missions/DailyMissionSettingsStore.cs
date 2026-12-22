using WordOs.Api.Endpoints;
using WordOs.Domain.Missions;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Missions;

/// <summary>The Daily Mission's settings as they stand now (rule R3).</summary>
public sealed class DailyMissionSettingsStore(WordOsDbContext db, IConfiguration configuration)
    : OwnerSettingsStore<DailyMissionSettings>(db, configuration, Key, DailyMissionSettings.SectionName)
{
    public const string Key = "daily_mission";
}
