using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using WordOs.Infrastructure.Ai;

namespace WordOs.Api.Missions;

// ── A screenplay, as far as this service believes it ─────────────────────────

public sealed record CastMember(string Id, string Role, string Name, string Voice);
public sealed record FilmLine(string Speaker, string Mood, string Action, string Text, IReadOnlyList<FilmHighlight> Highlights);
public sealed record FilmScene(string Place, string Time, List<FilmLine> Lines);

/// <summary>A question about what happened. <see cref="Correct"/> never leaves the server unasked.</summary>
public sealed record StoryQuestion(string Question, string Correct, List<string> Wrong);

public sealed record Screenplay(string Title, string TitleAr, string PremiseAr, List<CastMember> Cast,
    List<FilmScene> Scenes, List<StoryQuestion> Questions, HashSet<string> Used, double Coverage);

/// <summary>
/// Turns what the model wrote into what the app can draw (rule R2).
/// </summary>
public static class FilmScript
{
    /// <summary>
    /// The model's screenplay reduced to what the app can draw — or null when
    /// there is nothing playable in it. Every name is checked, the learner's
    /// words are found by <see cref="FilmWordMatcher"/>, and the model's own
    /// "used_words" is ignored: measured, it listed "quietude" for a line that
    /// said "quiet".
    /// </summary>
    public static Screenplay? Normalise(JsonElement root, WeeklyFilmOptions o, FilmWordMatcher matcher)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;

        var roles = o.Voices.Keys.ToHashSet();
        var cast = new List<CastMember>();
        var usedVoices = new HashSet<string>();
        var spare = 0;
        if (root.TryGetProperty("cast", out var castJson) && castJson.ValueKind == JsonValueKind.Array)
        {
            foreach (var c in castJson.EnumerateArray())
            {
                if (cast.Count >= o.MaxCast) break;
                var id = Str(c, "id");
                if (id.Length == 0 || cast.Any(x => x.Id == id)) continue;
                var role = Pick(Str(c, "role"), roles, o.Aliases) ?? roles.Except(cast.Select(x => x.Role)).First();
                var voiceName = o.Voices[role];
                if (!usedVoices.Add(voiceName) && spare < o.SpareVoices.Length)
                    usedVoices.Add(voiceName = o.SpareVoices[spare++]);
                var name = Trim(Str(c, "name"), 20);
                cast.Add(new CastMember(id, role, name.Length == 0 ? Title(role) : name, voiceName));
            }
        }
        if (cast.Count == 0) return null;

        var places = o.Places.ToHashSet();
        var moods = o.Moods.ToHashSet();
        var actions = o.Actions.ToHashSet();
        var times = new HashSet<string> { "day", "evening", "night" };
        var used = new HashSet<string>();
        var scenes = new List<FilmScene>();
        var total = 0;

        if (root.TryGetProperty("scenes", out var scenesJson) && scenesJson.ValueKind == JsonValueKind.Array)
        {
            foreach (var s in scenesJson.EnumerateArray())
            {
                if (scenes.Count >= o.MaxScenes || total >= o.MaxLines) break;
                var lines = new List<FilmLine>();
                if (s.TryGetProperty("lines", out var linesJson) && linesJson.ValueKind == JsonValueKind.Array)
                {
                    foreach (var l in linesJson.EnumerateArray())
                    {
                        if (total >= o.MaxLines) break;
                        var text = Regex.Replace(Str(l, "text"), @"\s+", " ").Trim();
                        if (text.Length == 0) continue;
                        if (text.Length > 240) text = text[..240];
                        var speaker = Str(l, "speaker");
                        if (cast.All(c => c.Id != speaker)) speaker = cast[lines.Count % cast.Count].Id;
                        var highlights = matcher.Find(text);
                        foreach (var h in highlights) used.Add(h.Word.ToLowerInvariant());
                        lines.Add(new FilmLine(
                            speaker,
                            Pick(Str(l, "mood"), moods, o.Aliases) ?? "neutral",
                            Pick(Str(l, "action"), actions, o.Aliases) ?? "idle",
                            text,
                            highlights));
                        total++;
                    }
                }
                if (lines.Count == 0) continue;
                scenes.Add(new FilmScene(
                    Pick(Str(s, "place"), places, o.Aliases) ?? o.Places[scenes.Count % o.Places.Length],
                    Pick(Str(s, "time"), times, o.Aliases) ?? "day",
                    lines));
            }
        }
        if (scenes.Count == 0) return null;

        // Only characters who speak are on stage.
        var speaking = scenes.SelectMany(s => s.Lines).Select(l => l.Speaker).ToHashSet();
        cast = cast.Where(c => speaking.Contains(c.Id)).ToList();

        return new Screenplay(
            Trim(Str(root, "title"), 60), Trim(Str(root, "title_ar"), 60), Trim(Str(root, "premise_ar"), 200),
            cast, scenes, QuestionsOf(root), used, matcher.Count == 0 ? 0 : (double)used.Count / matcher.Count);
    }

    private static string? Pick(string value, HashSet<string> allowed, Dictionary<string, string> aliases)
    {
        var v = value.Trim().ToLowerInvariant().Replace(' ', '_').Replace('-', '_');
        if (allowed.Contains(v)) return v;
        return aliases.TryGetValue(v, out var a) && allowed.Contains(a) ? a : null;
    }

    private static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? "" : "";

    private static string Trim(string? s, int max)
    {
        s = (s ?? "").Trim();
        return s.Length <= max ? s : s[..max];
    }

    private static string Title(string role) => char.ToUpperInvariant(role[0]) + role[1..].Replace('_', ' ');

    /// <summary>
    /// The story questions that can be asked: one right answer and three
    /// different wrong ones, or the question is dropped.
    /// </summary>
    private static List<StoryQuestion> QuestionsOf(JsonElement root)
    {
        var questions = new List<StoryQuestion>();
        if (!root.TryGetProperty("questions", out var list) || list.ValueKind != JsonValueKind.Array) return questions;

        foreach (var q in list.EnumerateArray())
        {
            var text = Trim(Str(q, "question"), 300);
            var correct = Trim(Str(q, "correct"), 200);
            if (text.Length == 0 || correct.Length == 0
                || !q.TryGetProperty("wrong", out var wrong) || wrong.ValueKind != JsonValueKind.Array) continue;

            var others = wrong.EnumerateArray()
                .Select(w => w.ValueKind == JsonValueKind.String ? Trim(w.GetString(), 200) : "")
                .Where(w => w.Length > 0 && !string.Equals(w, correct, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToList();
            if (others.Count == 3) questions.Add(new StoryQuestion(text, correct, others));
        }
        return questions;
    }
}

/// <summary>A learner's word found in a line: its span, and which word it is.</summary>
public sealed record FilmHighlight(int Start, int End, string Word);

/// <summary>
/// Finds the learner's words in a line of dialogue, inflected or not.
/// </summary>
/// <remarks>
/// The model says which words it used, and it is wrong often enough to matter
/// (measured: "quiet" reported as "quietude"). So the backend looks itself.
/// Forms are the regular English ones — -s, -es, -ed, -ing, a dropped final e,
/// y→ies/ied, a doubled consonant — and a listed "-ing" or "-ed" form also
/// matches its stem ("waiting" ↔ "wait"). Irregular forms are not found,
/// which only ever undercounts.
/// </remarks>
public sealed class FilmWordMatcher
{
    private readonly List<(string Word, Regex Pattern)> _patterns;

    public FilmWordMatcher(IEnumerable<string> words)
    {
        _patterns = words
            .Select(w => w.Trim())
            .Where(w => w.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(w => (w, new Regex(
                @"(?<![A-Za-z])(?:" + string.Join("|", Forms(w).OrderByDescending(f => f.Length).Select(Escape)) + @")(?![A-Za-z])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)))
            .ToList();
    }

    public int Count => _patterns.Count;

    public IReadOnlyList<FilmHighlight> Find(string line)
    {
        var found = new List<FilmHighlight>();
        foreach (var (word, pattern) in _patterns)
            foreach (Match m in pattern.Matches(line))
                if (!found.Any(f => m.Index < f.End && f.Start < m.Index + m.Length))
                    found.Add(new FilmHighlight(m.Index, m.Index + m.Length, word));
        return found.OrderBy(f => f.Start).ToList();
    }

    private static string Escape(string form) => Regex.Escape(form).Replace(@"\ ", @"\s+");

    private static IEnumerable<string> Forms(string word)
    {
        var w = word.ToLowerInvariant();
        var forms = new HashSet<string>(Inflect(w));
        foreach (var stem in Stems(w)) forms.UnionWith(Inflect(stem));
        return forms;
    }

    private static IEnumerable<string> Inflect(string w)
    {
        yield return w;
        if (w.Contains(' ')) yield break;
        yield return w + "s";
        yield return w + "es";
        yield return w + "ed";
        yield return w + "d";
        yield return w + "ing";
        yield return w + "ly";
        if (w.EndsWith('e')) yield return w[..^1] + "ing";
        if (w.EndsWith('y') && w.Length > 2 && !"aeiou".Contains(w[^2]))
        {
            yield return w[..^1] + "ies";
            yield return w[..^1] + "ied";
            yield return w[..^1] + "ily";
        }
        if (w.EndsWith("le")) yield return w[..^1] + "y";
        if (w.Length >= 3 && !"aeiouwxy".Contains(w[^1]) && "aeiou".Contains(w[^2]) && !"aeiou".Contains(w[^3]))
        {
            yield return w + w[^1] + "ed";
            yield return w + w[^1] + "ing";
        }
    }

    private static IEnumerable<string> Stems(string w)
    {
        if (w.Contains(' ')) yield break;
        foreach (var suffix in new[] { "ing", "ed" })
        {
            if (!w.EndsWith(suffix) || w.Length < suffix.Length + 3) continue;
            var stem = w[..^suffix.Length];
            yield return stem;
            yield return stem + "e";
            if (stem.Length > 2 && stem[^1] == stem[^2]) yield return stem[..^1];
        }
    }
}

public sealed class FilmUnavailableException(string message) : Exception(message);

/// <summary>Who writes the screenplay.</summary>
public interface IFilmScriptWriter
{
    /// <exception cref="FilmUnavailableException">No model wrote one.</exception>
    Task<ScriptResult> WriteAsync(ScriptRequest request, CancellationToken ct);
}

/// <summary>The AI service's screenplay endpoint.</summary>
public sealed class HttpFilmScriptWriter(HttpClient http, IOptions<AiServiceOptions> options) : IFilmScriptWriter
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    public async Task<ScriptResult> WriteAsync(ScriptRequest request, CancellationToken ct)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, "/ai/film/script")
        {
            Content = JsonContent.Create(request, options: Json),
        };
        var token = options.Value.Token;
        if (!string.IsNullOrEmpty(token)) message.Headers.Add("X-Service-Token", token);

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(message, ct);
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !ct.IsCancellationRequested)
        {
            throw new FilmUnavailableException("AI service unreachable");
        }
        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
                throw new FilmUnavailableException($"{(int)response.StatusCode}: {(body.Length <= 200 ? body : body[..200])}");
            using var doc = JsonDocument.Parse(body);
            var r = doc.RootElement;
            return new ScriptResult(
                r.GetProperty("screenplay").Clone(),
                r.TryGetProperty("model", out var m) ? m.GetString() ?? "" : "",
                r.TryGetProperty("prompt_version", out var p) ? p.GetString() ?? "" : "",
                r.TryGetProperty("tokens", out var t) && t.TryGetInt32(out var n) ? n : 0,
                r.TryGetProperty("fallback", out var f) && f.ValueKind == JsonValueKind.String ? f.GetString() : null);
        }
    }
}

public sealed record ScriptWord(string Text, string Meaning, string PartOfSpeech, string Definition);

public sealed record ScriptRequest(
    IReadOnlyList<ScriptWord> Words, string Level, int TargetLines, int MaxWordsPerLine, double MinCoverage,
    int MaxCast, int MaxScenes, int StoryQuestions, string[] Places, string[] Roles, string[] Moods, string[] Actions);

public sealed record ScriptResult(JsonElement Screenplay, string Model, string PromptVersion, int Tokens, string? Fallback);
