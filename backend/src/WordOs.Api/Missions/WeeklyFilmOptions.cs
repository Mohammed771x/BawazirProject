namespace WordOs.Api.Missions;

/// <summary>
/// How a film is made: the catalogue the app can draw, the voices, and the
/// limits of one run (rule R3).
/// </summary>
/// <remarks>
/// What the Owner may change from the admin site — how many words, how long,
/// whether at all — is <see cref="Domain.Missions.DailyMissionSettings"/>. This
/// is the part that has to agree with the app's drawings, so it ships with
/// them.
///
/// Arrays rather than lists: the configuration binder appends to a list that
/// already has items, and replaces an array — so a setting overrides these
/// defaults instead of adding to them.
/// </remarks>
public sealed class WeeklyFilmOptions
{
    public const string SectionName = "WeeklyFilm";

    public int MaxWordsPerLine { get; init; } = 18;
    public int MaxLines { get; init; } = 36;

    /// <summary>The share of the week's words a story should manage to use.</summary>
    public double MinCoverage { get; init; } = 0.7;
    public int MaxCast { get; init; } = 3;
    public int MaxScenes { get; init; } = 3;

    /// <summary>Screenplays asked for, at most, when the first misses the coverage.</summary>
    public int Screenplays { get; init; } = 2;
    public int VoiceParallel { get; init; } = 3;
    public int ScriptTimeoutSeconds { get; init; } = 90;

    /// <summary>
    /// Films made at once by one instance. Each is mostly waiting — on one text
    /// call and some twenty voices — but the voices share the machine with
    /// lessons, which come first.
    /// </summary>
    public int Parallel { get; init; } = 2;

    /// <summary>A film still "being made" after this long is not: its process is gone.</summary>
    public int StallMinutes { get; init; } = 6;

    // The catalogue: what the app can draw. The model is told these names and
    // nothing else reaches the app.
    public string[] Places { get; init; } =
        ["kitchen", "living_room", "garden", "park", "classroom", "clinic", "street", "cafe"];
    public string[] Moods { get; init; } =
        ["neutral", "happy", "sad", "surprised", "worried", "angry", "thinking", "excited"];
    public string[] Actions { get; init; } =
        ["idle", "wave", "point", "think", "shrug", "nod", "hands_up", "arms_crossed"];

    /// <summary>Role → Edge voice. The keys are the roles the app can draw.</summary>
    public Dictionary<string, string> Voices { get; init; } = new()
    {
        ["father"] = "en-US-AndrewNeural",
        ["mother"] = "en-US-AvaMultilingualNeural",
        ["son"] = "en-US-AnaNeural",
        ["daughter"] = "en-GB-MaisieNeural",
        ["grandpa"] = "en-US-RogerNeural",
        ["grandma"] = "en-GB-SoniaNeural",
        ["boy"] = "en-US-GuyNeural",
        ["girl"] = "en-US-EmmaMultilingualNeural",
        ["doctor"] = "en-GB-RyanNeural",
        ["teacher"] = "en-US-JennyNeural",
    };

    /// <summary>A second character with an already-cast role speaks in one of these.</summary>
    public string[] SpareVoices { get; init; } =
        ["en-US-BrianMultilingualNeural", "en-US-AriaNeural", "en-US-GuyNeural", "en-US-EmmaMultilingualNeural"];

    /// <summary>
    /// What the model says instead of a catalogue name, mapped back onto one.
    /// Measured on Groq: "curious", "determined", "yawn", "smile", "sit" came
    /// back even with the lists in the schema and the prompt.
    /// </summary>
    public Dictionary<string, string> Aliases { get; init; } = new()
    {
        ["curious"] = "thinking", ["thoughtful"] = "thinking", ["reflective"] = "thinking",
        ["confused"] = "thinking", ["determined"] = "excited", ["proud"] = "happy",
        ["cheerful"] = "happy", ["content"] = "happy", ["relaxed"] = "happy",
        ["peaceful"] = "happy", ["calm"] = "neutral", ["amused"] = "happy",
        ["bright"] = "happy", ["encouraging"] = "happy", ["confident"] = "happy",
        ["tired"] = "sad", ["upset"] = "sad", ["nervous"] = "worried",
        ["scared"] = "worried", ["anxious"] = "worried", ["shocked"] = "surprised",
        ["frustrated"] = "angry", ["patient"] = "neutral",
        ["smile"] = "nod", ["thumbs_up"] = "hands_up", ["cheer"] = "hands_up",
        ["clap"] = "hands_up", ["yawn"] = "shrug", ["sit"] = "idle", ["stand"] = "idle",
        ["walk"] = "idle", ["look"] = "point", ["listen"] = "nod", ["scratch_head"] = "think",
        ["morning"] = "day", ["afternoon"] = "day",
    };
}
