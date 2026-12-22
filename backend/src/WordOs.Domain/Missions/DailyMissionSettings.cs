namespace WordOs.Domain.Missions;

/// <summary>How much each signal counts in the Review Priority Score.</summary>
/// <remarks>Relative: they need not add up to anything.</remarks>
public sealed record PriorityWeights
{
    public double IncorrectAttempts { get; init; } = 35;
    public double FirstAttemptAccuracy { get; init; } = 20;
    public double OverallAccuracy { get; init; } = 15;
    public double RecentMistakes { get; init; } = 15;
    public double Retries { get; init; } = 5;
    public double PreviousReview { get; init; } = 5;
    public double TimeSinceRecall { get; init; } = 5;
}

/// <summary>
/// Every tunable of the Daily Mission, editable from the admin site.
/// </summary>
/// <remarks>
/// Rule R3. The defaults are here; a deployment may override them in the
/// <c>DailyMission</c> configuration section; and what the Owner saves in the
/// admin site (<c>product_settings</c>) wins over both without a deploy.
/// None of them is read by the pipeline, so changing one can never move a
/// word, a gap or a level.
/// </remarks>
public sealed record DailyMissionSettings : Common.IOwnerSettings
{
    public const string SectionName = "DailyMission";

    public bool Enabled { get; init; } = true;

    // ── The week ─────────────────────────────────────────────────────────────
    public bool RestDayEnabled { get; init; } = true;

    /// <summary>The day with no duties on it: the film and its questions.</summary>
    public DayOfWeek RestDay { get; init; } = DayOfWeek.Friday;

    /// <summary>The first day of a learning week, which lasts seven.</summary>
    public DayOfWeek WeekStartsOn { get; init; } = DayOfWeek.Saturday;

    // ── Duties ───────────────────────────────────────────────────────────────
    /// <summary>
    /// Whether a skill brings at most one sitting into a day — the learner's own
    /// daily target (ADR-126) — with the rest shown as waiting. Off, every word
    /// due is in today's mission however many there are.
    /// </summary>
    public bool CapDutiesAtDailyTarget { get; init; } = true;

    // ── Reinforcement ────────────────────────────────────────────────────────
    public bool ReinforcementEnabled { get; init; } = true;

    public ReinforcementMode[] Modes { get; init; } =
        [ReinforcementMode.MultipleChoice, ReinforcementMode.Reading, ReinforcementMode.Listening];

    /// <summary>The most words one reinforcement mission selects.</summary>
    public int ReinforcementWords { get; init; } = 10;

    /// <summary>Answers a word needs behind it before its accuracy means anything.</summary>
    public int MinAttemptHistory { get; init; } = 2;

    public int MinIncorrectAttempts { get; init; } = 4;
    public double LowAccuracy { get; init; } = 0.6;
    public int MinRecentMistakes { get; init; } = 2;
    public int RecentDays { get; init; } = 14;

    /// <summary>Days before a word that was used may be chosen again.</summary>
    public int ReviewCooldownDays { get; init; } = 7;
    public bool PreventRepeats { get; init; } = true;

    public PriorityWeights Weights { get; init; } = new();

    // ── The film ─────────────────────────────────────────────────────────────
    /// <summary>
    /// Off until the Owner says the film is ready; the admin site turns it on
    /// without a deploy. Off, the rest day is a day like any other.
    /// </summary>
    public bool FilmEnabled { get; init; }

    /// <summary>Start making it when the rest day's mission is made, so it is ready when tapped.</summary>
    public bool FilmAutoGenerate { get; init; } = true;

    /// <summary>Fewer words than this in the week and there is no film.</summary>
    public int FilmMinWords { get; init; } = 1;

    /// <summary>
    /// The most words the story is asked to carry. The questions after it ask
    /// about the whole week either way.
    /// </summary>
    public int FilmMaxWords { get; init; } = 20;

    public int FilmTargetLines { get; init; } = 22;

    /// <summary>Questions about the story itself, before the ones about words.</summary>
    public int FilmStoryQuestions { get; init; } = 3;

    /// <summary>Days a film's voices are stored after its week ends.</summary>
    public int FilmAudioRetentionDays { get; init; } = 7;

    /// <summary>How often one film may be attempted before the questions stand alone.</summary>
    public int FilmMaxAttempts { get; init; } = 3;

    /// <summary>
    /// What is wrong with these values, by field; empty when nothing is.
    /// </summary>
    public IReadOnlyDictionary<string, string[]> Problems()
    {
        var problems = new Dictionary<string, string[]>();
        void Range(string field, double value, double min, double max)
        {
            if (!(value >= min && value <= max)) problems[field] = [$"Must be between {min} and {max}."];
        }

        if (!Enum.IsDefined(RestDay)) problems["restDay"] = ["Unknown day."];
        if (!Enum.IsDefined(WeekStartsOn)) problems["weekStartsOn"] = ["Unknown day."];
        if (Modes is null || Modes.Length == 0 || Modes.Any(m => !Enum.IsDefined(m)))
            problems["modes"] = ["Choose at least one way to reinforce."];

        // Twenty is what the passage generator accepts as words to weave in.
        Range("reinforcementWords", ReinforcementWords, 1, 20);
        Range("minAttemptHistory", MinAttemptHistory, 1, 50);
        Range("minIncorrectAttempts", MinIncorrectAttempts, 1, 50);
        Range("lowAccuracy", LowAccuracy, 0, 1);
        Range("minRecentMistakes", MinRecentMistakes, 1, 50);
        Range("recentDays", RecentDays, 1, 365);
        Range("reviewCooldownDays", ReviewCooldownDays, 0, 365);
        Range("filmMinWords", FilmMinWords, 1, 20);
        Range("filmMaxWords", FilmMaxWords, 1, 30);
        Range("filmTargetLines", FilmTargetLines, 8, 34);
        Range("filmStoryQuestions", FilmStoryQuestions, 0, 5);
        Range("filmAudioRetentionDays", FilmAudioRetentionDays, 0, 90);
        Range("filmMaxAttempts", FilmMaxAttempts, 1, 10);

        double[] weights = Weights is null ? [] :
        [
            Weights.IncorrectAttempts, Weights.FirstAttemptAccuracy, Weights.OverallAccuracy,
            Weights.RecentMistakes, Weights.Retries, Weights.PreviousReview, Weights.TimeSinceRecall,
        ];
        if (weights.Length == 0 || weights.Any(x => !(x >= 0 && x <= 100)) || weights.Sum() <= 0)
            problems["weights"] = ["Each weight is 0 to 100, and one must be above zero."];

        return problems;
    }
}

/// <summary>A learning week: seven local days.</summary>
public readonly record struct LearningWeek(DateOnly Start, DateOnly End)
{
    public static LearningWeek Containing(DateOnly day, DayOfWeek startsOn)
    {
        var start = day.AddDays(-(((int)day.DayOfWeek - (int)startsOn + 7) % 7));
        return new LearningWeek(start, start.AddDays(6));
    }
}

/// <summary>One document of owner-edited settings.</summary>
public class ProductSetting
{
    private ProductSetting() { } // EF Core

    public string Key { get; private set; } = string.Empty;

    public string ValueJson { get; private set; } = "{}";

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public static ProductSetting Create(string key, string json, Guid by, DateTimeOffset now) =>
        new() { Key = key, ValueJson = json, UpdatedBy = by, UpdatedAt = now };

    public void Replace(string json, Guid by, DateTimeOffset now) =>
        (ValueJson, UpdatedBy, UpdatedAt) = (json, by, now);
}
