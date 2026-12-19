using WordOs.Domain.Common;

namespace WordOs.Domain.Missions;

/// <summary>What a learner's day is made of (ADR-145).</summary>
public enum MissionType
{
    /// <summary>The words officially due, across the five skills.</summary>
    CoreSkillDuties,

    /// <summary>Nothing is due: words they struggled with, in a way they choose.</summary>
    SupplementalVocabularyReview,

    /// <summary>The rest day: this week's words as a film, then questions on it.</summary>
    WeeklyFilm,
}

public enum MissionStatus
{
    /// <summary>Handed out, nothing done yet.</summary>
    Pending,
    InProgress,
    Completed,

    /// <summary>Begun, and the day ended before it did.</summary>
    Abandoned,

    /// <summary>The day ended without it being begun.</summary>
    Expired,
}

public enum MissionItemType
{
    /// <summary>One word at one skill, due by the official pipeline.</summary>
    SkillDuty,

    /// <summary>A word chosen for reinforcement. Never officially due.</summary>
    ReinforcementWord,

    /// <summary>Watching the week's film.</summary>
    Film,

    /// <summary>A word of the week, asked about after the film.</summary>
    FilmWord,
}

public enum MissionItemStatus
{
    Pending,
    Completed,

    /// <summary>
    /// No longer part of the day: the word was deleted, or the passage the
    /// learner chose never used it. Counted in nothing, kept as a record.
    /// </summary>
    Cancelled,
}

/// <summary>The three ways to go over the same difficult words.</summary>
public enum ReinforcementMode
{
    MultipleChoice,
    Reading,
    Listening,
}

/// <summary>
/// One learner's plan for one local day.
/// </summary>
/// <remarks>
/// <para>It organises and never decides. Which words are due, what passes and
/// what comes next belong to the pipeline (<see cref="Words.Word"/>); this
/// records which of those duties today is made of, and reads the pipeline's own
/// records to know when they are done. Deleting every row of these tables would
/// cost a learner a progress bar and not one day of their vocabulary.</para>
///
/// <para>One per learner per <see cref="MissionDate"/>, enforced by a unique
/// index, so reopening the app finds the same one.</para>
/// </remarks>
public class DailyMission
{
    private readonly List<DailyMissionItem> _items = [];

    private DailyMission() { } // EF Core

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid UserId { get; private set; }

    /// <summary>The learner's own calendar day.</summary>
    public DateOnly MissionDate { get; private set; }

    /// <summary>Minutes ahead of UTC the learner's phone was when it was made.</summary>
    public int UtcOffsetMinutes { get; private set; }

    public MissionType MissionType { get; private set; }

    public MissionStatus Status { get; private set; } = MissionStatus.Pending;

    public int TotalItems { get; private set; }

    public int CompletedItems { get; private set; }

    /// <summary>0–100, whole.</summary>
    public int CompletionPercentage { get; private set; }

    /// <summary>How the learner last chose to reinforce, when that is what today is.</summary>
    public ReinforcementMode? ReinforcementMode { get; private set; }

    public DateOnly? WeeklyCycleStart { get; private set; }

    public DateOnly? WeeklyCycleEnd { get; private set; }

    public Guid? FilmId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public IReadOnlyList<DailyMissionItem> Items => _items;

    public static DailyMission Create(
        Guid userId, DateOnly date, int utcOffsetMinutes, MissionType type, DateTimeOffset now) => new()
    {
        UserId = userId,
        MissionDate = date,
        UtcOffsetMinutes = utcOffsetMinutes,
        MissionType = type,
        CreatedAt = now,
        UpdatedAt = now,
    };

    /// <summary>Items that are part of today as it now stands.</summary>
    /// <remarks>
    /// A day can change kind: a learner with nothing due adds five words, and
    /// now has duties. Reinforcement already done stays counted — progress is
    /// never taken back — and what was not done stops being asked for.
    /// </remarks>
    public IEnumerable<DailyMissionItem> Counted => _items.Where(i =>
        i.Status != MissionItemStatus.Cancelled
        && (i.Status == MissionItemStatus.Completed || Belongs(i.ItemType)));

    private bool Belongs(MissionItemType type) => MissionType switch
    {
        MissionType.CoreSkillDuties => type == MissionItemType.SkillDuty,
        MissionType.SupplementalVocabularyReview => type == MissionItemType.ReinforcementWord,
        _ => type is MissionItemType.Film or MissionItemType.FilmWord,
    };

    public DailyMissionItem? Find(MissionItemType type, Guid? wordId, SkillType? skill = null) =>
        _items.FirstOrDefault(i => i.ItemType == type && i.WordId == wordId && i.Skill == skill);

    public DailyMissionItem Add(
        MissionItemType type, Guid? wordId, DateTimeOffset now, SkillType? skill = null,
        double? priority = null, int? incorrectAttempts = null)
    {
        if (Find(type, wordId, skill) is { } existing)
        {
            existing.Restore();
            return existing;
        }

        var item = DailyMissionItem.Create(
            Id, type, wordId, skill, priority, incorrectAttempts, _items.Count, now);
        _items.Add(item);
        return item;
    }

    public void BecomeKind(MissionType type, DateTimeOffset now)
    {
        MissionType = type;
        UpdatedAt = now;
    }

    public void AttachFilm(Guid filmId, DateOnly cycleStart, DateOnly cycleEnd)
    {
        FilmId = filmId;
        WeeklyCycleStart = cycleStart;
        WeeklyCycleEnd = cycleEnd;
    }

    public void Choose(ReinforcementMode mode, DateTimeOffset now)
    {
        ReinforcementMode = mode;
        UpdatedAt = now;
    }

    /// <summary>The learner began something in it. True the first time.</summary>
    public bool Start(DateTimeOffset now)
    {
        if (StartedAt is not null) return false;
        StartedAt = now;
        UpdatedAt = now;
        if (Status == MissionStatus.Pending) Status = MissionStatus.InProgress;
        return true;
    }

    /// <summary>
    /// Recomputes the figures from the items. True when this finished the day.
    /// </summary>
    public bool Recount(DateTimeOffset now)
    {
        var counted = Counted.ToList();
        var done = counted.Count(i => i.Status == MissionItemStatus.Completed);
        var percentage = counted.Count == 0 ? 0 : (int)Math.Floor(100.0 * done / counted.Count);

        if (counted.Count != TotalItems || done != CompletedItems || percentage != CompletionPercentage)
            UpdatedAt = now;
        (TotalItems, CompletedItems, CompletionPercentage) = (counted.Count, done, percentage);

        // A day already over keeps its verdict; only its figures move.
        if (Status is MissionStatus.Abandoned or MissionStatus.Expired) return false;

        if (counted.Count > 0 && done == counted.Count)
        {
            if (Status == MissionStatus.Completed) return false;
            Start(now);
            Status = MissionStatus.Completed;
            CompletedAt = now;
            return true;
        }

        // More became due after the day was finished: it is open again, and
        // what was done stays done.
        if (Status == MissionStatus.Completed)
        {
            Status = MissionStatus.InProgress;
            CompletedAt = null;
        }
        return false;
    }

    /// <summary>The day is over. True when it had been begun and not finished.</summary>
    public bool Close(DateTimeOffset now)
    {
        if (Status is not (MissionStatus.Pending or MissionStatus.InProgress)) return false;
        Status = StartedAt is null ? MissionStatus.Expired : MissionStatus.Abandoned;
        UpdatedAt = now;
        return Status == MissionStatus.Abandoned;
    }
}

/// <summary>One thing in a day's mission.</summary>
public class DailyMissionItem
{
    private DailyMissionItem() { } // EF Core

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid MissionId { get; private set; }

    public int Position { get; private set; }

    /// <summary>Null only for watching the film, which is about no one word.</summary>
    public Guid? WordId { get; private set; }

    /// <summary>The official skill, for a duty. Null for everything supplemental.</summary>
    public SkillType? Skill { get; private set; }

    public MissionItemType ItemType { get; private set; }

    /// <summary>Why this word and not another (<see cref="ReinforcementPolicy"/>).</summary>
    public double? PriorityScore { get; private set; }

    public int? IncorrectAttempts { get; private set; }

    public MissionItemStatus Status { get; private set; } = MissionItemStatus.Pending;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    internal static DailyMissionItem Create(
        Guid missionId, MissionItemType type, Guid? wordId, SkillType? skill, double? priority,
        int? incorrectAttempts, int position, DateTimeOffset now) => new()
    {
        MissionId = missionId,
        ItemType = type,
        WordId = wordId,
        Skill = skill,
        PriorityScore = priority is { } p ? Math.Round(p, 2) : null,
        IncorrectAttempts = incorrectAttempts,
        Position = position,
        CreatedAt = now,
    };

    /// <summary>True the first time. Completion is never taken back.</summary>
    public bool Complete(DateTimeOffset at)
    {
        if (Status == MissionItemStatus.Completed) return false;
        Status = MissionItemStatus.Completed;
        CompletedAt = at;
        return true;
    }

    public void Cancel()
    {
        if (Status == MissionItemStatus.Pending) Status = MissionItemStatus.Cancelled;
    }

    public void Restore()
    {
        if (Status == MissionItemStatus.Cancelled) Status = MissionItemStatus.Pending;
    }
}
