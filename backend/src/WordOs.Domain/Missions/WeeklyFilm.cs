using WordOs.Domain.Common;

namespace WordOs.Domain.Missions;

public enum FilmStatus
{
    /// <summary>Being written and voiced.</summary>
    Generating,
    Ready,

    /// <summary>The last attempt failed; another may be asked for.</summary>
    Failed,
}

/// <summary>
/// The film made from one learner's week of words.
/// </summary>
/// <remarks>
/// One per learner per learning week, by a unique index, so opening the app
/// again finds the same film. The model writes a screenplay of symbols and
/// dialogue; the app draws it (ADR-146). It reads words and changes none.
/// </remarks>
public class WeeklyFilm
{
    private WeeklyFilm() { } // EF Core

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid UserId { get; private set; }

    public DateOnly CycleStart { get; private set; }

    public DateOnly CycleEnd { get; private set; }

    public FilmStatus Status { get; private set; } = FilmStatus.Generating;

    /// <summary>
    /// The instant the week's words were read. A word added after it belongs to
    /// next week's film, so no word falls between two.
    /// </summary>
    public DateTimeOffset WordsCutoffAt { get; private set; }

    /// <summary>Every word added in the week.</summary>
    public List<Guid> WordIds { get; private set; } = [];

    /// <summary>Those the dialogue really says, found by this service and not claimed by the model.</summary>
    public List<Guid> UsedWordIds { get; private set; } = [];

    public CefrLevel Level { get; private set; }

    public string Title { get; private set; } = string.Empty;

    /// <summary>The screenplay as the app plays it, without the voices.</summary>
    public string? ScriptJson { get; private set; }

    /// <summary>The questions about the story, answers included — never sent whole.</summary>
    public string? QuestionsJson { get; private set; }

    /// <summary>
    /// The voices, one entry per line, gzipped JSON. Dropped some days after
    /// the week ends: it is most of the row's size, and can be made again.
    /// </summary>
    public byte[]? AudioPack { get; private set; }

    public string AiModel { get; private set; } = string.Empty;

    public string PromptVersion { get; private set; } = string.Empty;

    public int AiTokens { get; private set; }

    public int Attempts { get; private set; } = 1;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset AttemptedAt { get; private set; }

    public DateTimeOffset? GeneratedAt { get; private set; }

    public DateTimeOffset? OpenedAt { get; private set; }

    public DateTimeOffset? WatchedAt { get; private set; }

    public static WeeklyFilm Claim(
        Guid userId, LearningWeek week, IEnumerable<Guid> wordIds, CefrLevel level, DateTimeOffset now) => new()
    {
        UserId = userId,
        CycleStart = week.Start,
        CycleEnd = week.End,
        WordIds = wordIds.ToList(),
        Level = level,
        WordsCutoffAt = now,
        CreatedAt = now,
        AttemptedAt = now,
    };

    public void Retry(DateTimeOffset now)
    {
        Status = FilmStatus.Generating;
        Attempts++;
        AttemptedAt = now;
    }

    public void Produce(
        string title, string scriptJson, string? questionsJson, byte[]? audio, IEnumerable<Guid> used,
        string model, string promptVersion, int tokens, DateTimeOffset now)
    {
        Title = title;
        ScriptJson = scriptJson;
        QuestionsJson = questionsJson;
        AudioPack = audio;
        UsedWordIds = used.ToList();
        AiModel = model;
        PromptVersion = promptVersion;
        AiTokens += tokens;
        GeneratedAt = now;
        Status = FilmStatus.Ready;
    }

    public void Fail(int tokens)
    {
        AiTokens += tokens;
        Status = FilmStatus.Failed;
    }

    /// <summary>True the first time.</summary>
    public bool Open(DateTimeOffset now)
    {
        if (OpenedAt is not null) return false;
        OpenedAt = now;
        return true;
    }

    /// <summary>True the first time.</summary>
    public bool Watch(DateTimeOffset now)
    {
        if (WatchedAt is not null) return false;
        OpenedAt ??= now;
        WatchedAt = now;
        return true;
    }
}
