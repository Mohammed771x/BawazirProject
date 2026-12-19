using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using WordOs.Application.Abstractions;
using WordOs.Domain.Missions;
using WordOs.Domain.Review;
using WordOs.Domain.Words;
using WordOs.Api.Endpoints;

namespace WordOs.Api.Missions;

/// <summary>
/// A film at rest and in flight: how its screenplay and voices are stored, and
/// the one document the app plays.
/// </summary>
public static class FilmContent
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <param name="Words">When each word is said, so the mouth moves with it.</param>
    public sealed record LineAudio(string? Audio, string? MimeType, int DurationMs, IReadOnlyList<SpokenWordTime>? Words);

    public sealed record SpokenWordTime(int Start, int End, int CharStart, int CharEnd);

    public static string ScriptJson(Screenplay play) => JsonSerializer.Serialize(new
    {
        title = play.Title,
        titleAr = play.TitleAr,
        premiseAr = play.PremiseAr,
        cast = play.Cast.Select((c, i) => new { id = c.Id, role = c.Role, name = c.Name, variant = i }),
        scenes = play.Scenes.Select(s => new
        {
            place = s.Place,
            time = s.Time,
            cast = s.Lines.Select(l => l.Speaker).Distinct().ToList(),
            lines = s.Lines.Select(l => new
            {
                speaker = l.Speaker,
                mood = l.Mood,
                action = l.Action,
                text = l.Text,
                highlights = l.Highlights.Select(h => new { charStart = h.Start, charEnd = h.End, word = h.Word }),
            }).ToList(),
        }).ToList(),
    }, Json);

    public static string QuestionsJson(IReadOnlyList<StoryQuestion> questions) => JsonSerializer.Serialize(questions, Json);

    public static List<StoryQuestion> QuestionsOf(WeeklyFilm film) =>
        film.QuestionsJson is null ? [] : JsonSerializer.Deserialize<List<StoryQuestion>>(film.QuestionsJson, Json) ?? [];

    public static LineAudio AudioOf(string text, SynthesizedSpeech? speech) => new(
        speech?.Audio, speech?.MimeType, speech?.DurationMs ?? EstimateMs(text),
        speech?.Words.Select(w => new SpokenWordTime(w.StartMs, w.EndMs, w.CharStart, w.CharEnd)).ToList());

    /// <summary>
    /// Gzip takes back most of what base64 added, so a film's voices are about
    /// the size of its MP3s: some 400 KB.
    /// </summary>
    public static byte[] Pack(IReadOnlyList<LineAudio> lines)
    {
        using var packed = new MemoryStream();
        using (var gzip = new GZipStream(packed, CompressionLevel.Optimal)) JsonSerializer.Serialize(gzip, lines, Json);
        return packed.ToArray();
    }

    private static List<LineAudio> Unpack(byte[]? packed)
    {
        if (packed is null) return [];
        using var gzip = new GZipStream(new MemoryStream(packed), CompressionMode.Decompress);
        return JsonSerializer.Deserialize<List<LineAudio>>(gzip, Json) ?? [];
    }

    public static JsonObject ToResponse(WeeklyFilm film, IReadOnlyList<Word> words)
    {
        var play = JsonNode.Parse(film.ScriptJson!)!.AsObject();
        var audio = Unpack(film.AudioPack);
        var i = 0;

        foreach (var line in play["scenes"]!.AsArray().SelectMany(s => s!["lines"]!.AsArray()))
        {
            var voice = i < audio.Count ? audio[i] : new LineAudio(null, null, EstimateMs((string)line!["text"]!), null);
            line!["audio"] = voice.Audio;
            line["mimeType"] = voice.MimeType;
            line["durationMs"] = voice.DurationMs;
            line["words"] = JsonSerializer.SerializeToNode(voice.Words, Json);
            i++;
        }

        play["id"] = film.Id;
        play["generatedAt"] = film.GeneratedAt;
        play["level"] = film.Level.ToString();
        play["words"] = JsonSerializer.SerializeToNode(words.OrderBy(w => film.WordIds.IndexOf(w.Id)).Select(w => new
        {
            wordId = w.Id,
            text = w.Text,
            meaning = w.Meaning,
            partOfSpeech = w.PartOfSpeech,
            used = film.UsedWordIds.Contains(w.Id),
        }), Json);
        return play;
    }

    /// <summary>A line with no voice is shown for as long as it would take to say.</summary>
    private static int EstimateMs(string text) =>
        600 + text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length * 380;
}

/// <summary>
/// What is asked after the film, as items of the weekly review's own engine.
/// </summary>
/// <remarks>
/// Four kinds, in the order the owner's brief lists them: what happened, which
/// word was said, what it means, and what it meant in the line it was said in.
/// The engine shuffles, marks and requeues all of them as it always has.
/// </remarks>
public static class FilmQuestions
{
    private const string Blank = "_____";

    public static IReadOnlyList<WeeklyReviewItem> Build(
        WeeklyFilm film, IReadOnlyList<Word> words, IReadOnlyList<Word> others, int storyQuestions, Random random)
    {
        var questions = new List<WeeklyReviewItem>();

        // The story first, while it is fresh, and before any question gives a
        // line of it away.
        foreach (var q in FilmContent.QuestionsOf(film).Take(storyQuestions))
            questions.Add(WeeklyReviewItem.Create(null, q.Question,
                WeeklyReviewEndpoints.Shuffled(q.Wrong.Append(q.Correct), random), q.Correct, ReviewQuestionKind.Story));

        var lines = LinesByWord(film);
        var meanings = words.Concat(others).Select(w => w.Meaning).ToList();
        var texts = words.Concat(others).Select(w => w.Text).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var i = 0;
        foreach (var word in WeeklyReviewEndpoints.Shuffled(words, random))
        {
            // Said in the film: alternately which word it was, and what it
            // meant there. Not said: what it means, as any week would ask.
            if (!lines.TryGetValue(word.Text, out var said))
            {
                questions.Add(WeeklyReviewEndpoints.MeaningQuestion(word, meanings, random));
                continue;
            }

            var wrong = texts.Where(t => !string.Equals(t, word.Text, StringComparison.OrdinalIgnoreCase)).ToList();
            if (i++ % 2 == 1 && wrong.Count >= 3)
                questions.Add(WeeklyReviewItem.Create(word.Id, said.WithBlank,
                    WeeklyReviewEndpoints.Shuffled(
                        WeeklyReviewEndpoints.Shuffled(wrong, random).Take(3).Append(word.Text), random),
                    word.Text, ReviewQuestionKind.Gap));
            else
                questions.Add(WeeklyReviewItem.Create(word.Id, word.Text,
                    WeeklyReviewEndpoints.BuildOptions(word.Meaning, meanings, random), word.Meaning,
                    ReviewQuestionKind.Context, said.Line));
        }
        return questions;
    }

    /// <summary>For each word the film says, the first line that says it.</summary>
    private static Dictionary<string, (string Line, string WithBlank)> LinesByWord(WeeklyFilm film)
    {
        var found = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
        if (film.ScriptJson is null) return found;

        foreach (var line in JsonNode.Parse(film.ScriptJson)!["scenes"]!.AsArray().SelectMany(s => s!["lines"]!.AsArray()))
        {
            var text = (string)line!["text"]!;
            foreach (var h in line["highlights"]!.AsArray())
            {
                int start = (int)h!["charStart"]!, end = (int)h["charEnd"]!;
                found.TryAdd((string)h["word"]!, (text, text[..start] + Blank + text[end..]));
            }
        }
        return found;
    }
}
