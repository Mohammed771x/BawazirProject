using System.Globalization;

namespace WordOs.Api.Reports;

public sealed class WeeklyReportOptions
{
    public bool Enabled { get; init; } = true;
    public DayOfWeek ReportDay { get; init; } = DayOfWeek.Friday;
    public string DefaultTimeZone { get; init; } = "Asia/Riyadh";
    public int PollMinutes { get; init; } = 5;
    public int BatchSize { get; init; } = 100;
    public int ReturnWindowDays { get; init; } = 7;
}

/// <summary>WeekEnd is inclusive. UTC bounds are half-open and can be 167 or 169 hours apart.</summary>
public readonly record struct ReportWeek(DateOnly End, TimeZoneInfo Zone)
{
    public DateOnly Start => End.AddDays(-6);
    public DateTimeOffset From => Midnight(Start, Zone);
    public DateTimeOffset Until => Midnight(End.AddDays(1), Zone);
    public DateOnly Day(DateTimeOffset at) => LocalDate(at, Zone);

    public static ReportWeek LastClosed(DateTimeOffset now, TimeZoneInfo zone, DayOfWeek reportDay)
    {
        var yesterday = LocalDate(now, zone).AddDays(-1);
        return new(yesterday.AddDays(-((7 + (int)yesterday.DayOfWeek - (int)reportDay) % 7)), zone);
    }

    private static DateOnly LocalDate(DateTimeOffset at, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);

    private static DateTimeOffset Midnight(DateOnly day, TimeZoneInfo zone)
    {
        var wall = day.ToDateTime(TimeOnly.MinValue);
        while (zone.IsInvalidTime(wall)) wall = wall.AddMinutes(1);
        var offset = zone.IsAmbiguousTime(wall) ? zone.GetAmbiguousTimeOffsets(wall).Max() : zone.GetUtcOffset(wall);
        return new DateTimeOffset(wall, offset).ToUniversalTime();
    }

    // UTC on legacy profiles was a placeholder. A phone explicitly in UTC sends Etc/UTC.
    public static string? PhoneZone(string? name, int? offset)
    {
        if (name is { Length: > 0 and <= 64 } && TimeZoneInfo.TryFindSystemTimeZoneById(name, out var zone))
            return zone.Id == "UTC" ? "Etc/UTC" : zone.Id;
        return offset is >= -720 and <= 840 ? $"offset:{offset.Value.ToString(CultureInfo.InvariantCulture)}" : null;
    }

    public static TimeZoneInfo Resolve(string saved, int? missionOffset, string fallback)
    {
        if (saved.StartsWith("offset:", StringComparison.Ordinal)
            && int.TryParse(saved.AsSpan(7), CultureInfo.InvariantCulture, out var minutes))
            missionOffset = minutes;
        else if (saved != "UTC" && TimeZoneInfo.TryFindSystemTimeZoneById(saved, out var zone))
            return zone;
        if (missionOffset is >= -720 and <= 840)
        {
            var id = PhoneZone(null, missionOffset)!;
            return TimeZoneInfo.CreateCustomTimeZone(id, TimeSpan.FromMinutes(missionOffset.Value), id, id);
        }
        return TimeZoneInfo.FindSystemTimeZoneById(fallback);
    }
}
