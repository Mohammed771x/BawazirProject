using WordOs.Domain.Common;

namespace WordOs.Api.Admin;

/// <summary>Initial operating assumptions, not learned baselines. See ADR-150.</summary>
public sealed class DifficultyOptions
{
    public int MinimumAttempts { get; init; } = 30;
    public int MinimumActivities { get; init; } = 10;
    public int MinimumLearners { get; init; } = 5;
    public int MinimumTimed { get; init; } = 10;
    public int MinimumFirst { get; init; } = 10;
    public int MaxResponseMs { get; init; } = 600000;
    public int FirstWeight { get; init; } = 35;
    public int RetryWeight { get; init; } = 25;
    public int AbandonWeight { get; init; } = 25;
    public int TimeWeight { get; init; } = 15;
    public double HighFailure { get; init; } = .4;
    public double HighRetry { get; init; } = .35;
    public double HighAbandonment { get; init; } = .25;
    public double SlowMultiple { get; init; } = 1.5;
    public int RepeatedErrors { get; init; } = 3;
    public Dictionary<string, int> NormalMs { get; init; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["READING"] = 20000, ["LISTENING"] = 25000, ["SPEAKING"] = 30000,
        ["SPELLING"] = 15000, ["WRITING"] = 60000,
    };

    public bool Valid() => MinimumAttempts > 0 && MinimumActivities > 0 && MinimumLearners > 0
        && MinimumTimed > 0 && MinimumFirst > 0 && RepeatedErrors >= 2
        && new[] { HighFailure, HighRetry, HighAbandonment }.All(v => v is >= 0 and <= 1)
        && SlowMultiple > 1 && double.IsFinite(SlowMultiple)
        && new[] { FirstWeight, RetryWeight, AbandonWeight, TimeWeight }.All(w => w is >= 0 and <= 100)
        && FirstWeight + RetryWeight + AbandonWeight + TimeWeight == 100
        && Enum.GetValues<SkillType>().All(k => NormalMs.TryGetValue(k.ToWire(), out var ms)
            && ms > 0 && ms <= MaxResponseMs);
}
