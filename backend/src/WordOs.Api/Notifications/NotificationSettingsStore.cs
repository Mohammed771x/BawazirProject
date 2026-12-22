using WordOs.Api.Endpoints;
using WordOs.Domain.Notifications;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Notifications;

/// <summary>The notifications' settings as they stand now (rule R3).</summary>
public sealed class NotificationSettingsStore(WordOsDbContext db, IConfiguration configuration)
    : OwnerSettingsStore<NotificationSettings>(db, configuration, Key, NotificationSettings.SectionName)
{
    public const string Key = "notifications";
}
