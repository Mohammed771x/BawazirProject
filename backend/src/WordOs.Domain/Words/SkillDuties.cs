using WordOs.Domain.Common;
using WordOs.Domain.Levels;

namespace WordOs.Domain.Words;

/// <summary>
/// What is officially due at a skill, in the order it is practised.
/// </summary>
/// <remarks>
/// Not a new rule: whether a word is due is <see cref="Word.IsEligibleFor"/>'s
/// answer alone. This is the order and the sitting size that starting a session
/// always used, in one place, so the Daily Mission lists exactly the words the
/// session behind it will open (ADR-145).
/// </remarks>
public static class SkillDuties
{
    public static IReadOnlyList<Word> Due(IEnumerable<Word> words, SkillType skill, DateTimeOffset now) =>
        words
            .Where(w => w.IsEligibleFor(skill, now))
            .OrderBy(w => w.SkillState(skill).AvailableAt ?? w.AddedAt)
            .ThenBy(w => w.AddedAt)
            .ToList();

    /// <summary>
    /// The most words one sitting takes: the learner's target for the skill, and
    /// at most ten below B1 whatever the target says (ADR-126).
    /// </summary>
    /// <remarks>
    /// The level is the skill's own, or Reading's for Spelling, which carries
    /// none (ADR-008).
    /// </remarks>
    public static int SittingSize(
        IReadOnlyDictionary<SkillType, SkillLevel> levels, SkillType skill, WordOsConfiguration config)
    {
        var own = levels.GetValueOrDefault(skill);
        return config.SessionWordCap(
            own?.UserSelectedLevel
            ?? levels.GetValueOrDefault(SkillType.Reading)?.UserSelectedLevel
            ?? CefrLevel.B1,
            own?.DailyTargetWords ?? config.DefaultDailyTarget);
    }
}
