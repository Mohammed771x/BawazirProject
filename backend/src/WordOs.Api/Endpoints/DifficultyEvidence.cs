using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Sessions;
using WordOs.Infrastructure.Ai;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Endpoints;

/// <summary>Stable dimensions for the attempt log. No questions, answers or transcripts (ADR-150).</summary>
public static class DifficultyEvidence
{
    public const string Unknown = "UNKNOWN";
    public const string Rules = "answer-key-v1";
    public const string Conversation = "SPEAKING_CONVERSATION";

    public static string Template(SkillSession session, SessionItem? item) => session.Skill switch
    {
        // The first AI call on a writing session is the evaluator, never the template.
        SkillType.Writing or SkillType.Spelling when item is null => Unknown,
        SkillType.Writing => item?.PromptKey?.ToWire() ?? "WRITE_SENTENCE",
        SkillType.Spelling => $"{item?.InputMode?.ToWire() ?? Unknown}/{item?.ClueKind?.ToWire() ?? Unknown}",
        _ => string.IsNullOrWhiteSpace(session.PromptVersion) ? Unknown : session.PromptVersion,
    };

    public static string Version(string? prompt, string? model) =>
        string.IsNullOrWhiteSpace(prompt) ? Unknown : string.IsNullOrWhiteSpace(model) ? prompt : $"{prompt} · {model}";

    public static object Opened(SkillSession session, string? studentLevel, int words, bool reinforcement)
    {
        var item = session.CurrentItem;
        return new
        {
            practice = session.IsPractice, words, reinforcement, studentLevel,
            exerciseId = session.Id, itemType = item?.Type.ToWire() ?? Conversation,
            exerciseTemplate = Template(session, item),
            evaluationVersion = session.Skill is SkillType.Writing or SkillType.Speaking ? Unknown : Rules,
        };
    }

    public static object Answer(SkillSession session, SessionItem item, bool requeued, string evaluationVersion) =>
        new
        {
            exerciseId = session.Id, itemId = item.Id, itemType = item.Type.ToWire(),
            exerciseTemplate = Template(session, item), evaluationVersion, requeued, practice = session.IsPractice,
        };

    public static void Failed(WordOsDbContext db, SkillSession session, SessionItem? item,
        DateTimeOffset now, int? elapsedMs, string reason, string version = Unknown)
    {
        ServerEvents.Add(db, session.UserId, AnalyticsEventNames.SkillEvaluationFailed, now,
            sessionId: session.Id, wordId: item?.WordId, skill: session.Skill, level: session.LevelUsed,
            attempt: item?.Attempts + 1, durationMs: elapsedMs,
            props: new
            {
                exerciseId = session.Id, itemId = item?.Id, itemType = item?.Type.ToWire() ?? Conversation,
                exerciseTemplate = Template(session, item), evaluationVersion = version,
                reason, practice = session.IsPractice,
            });
    }

    // Capacity refusal happens before the resilience decorator can return a fallback.
    public static async Task<T> EvaluateAsync<T>(Func<Task<T>> call, WordOsDbContext db, SkillSession session,
        SessionItem? item, int? elapsedMs, TimeProvider clock, CancellationToken ct)
    {
        try { return await call(); }
        catch (AiCapacityException)
        {
            Failed(db, session, item, clock.GetUtcNow(), elapsedMs, "capacity");
            await db.SaveChangesAsync(ct);
            throw;
        }
    }
}
