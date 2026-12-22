using Microsoft.EntityFrameworkCore;
using WordOs.Api.Admin;
using WordOs.Api.Missions;
using WordOs.Api.Progress;
using WordOs.Domain.Common;
using WordOs.Domain.Missions;
using WordOs.Domain.Review;
using WordOs.Domain.Rewards;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Rewards;

/// <summary>One finished piece of learning that XP is given for.</summary>
/// <param name="Key">Names it for good, so it is paid for once.</param>
public readonly record struct EarnedXp(XpReason Reason, string Key, DateTimeOffset At);

/// <param name="Days">Learning days this week.</param>
/// <param name="Needed">What makes a week consistent.</param>
/// <param name="DaysLeft">Days of this week still open, today included while nothing is finished in it.</param>
public sealed record ThisWeek(int Days, int Needed, int DaysLeft);

public sealed record Evidence(RewardFacts Facts, IReadOnlyList<EarnedXp> Xp, ThisWeek Week, bool FilmOn);

/// <summary>
/// What a learner has really done, read from the records the pipeline, the
/// mission and the reviews keep for themselves.
/// </summary>
/// <remarks>
/// Reads only. Nothing in learning calls this, waits for it or knows it exists,
/// which is what keeps a reward from ever touching a word's state or its gap.
/// </remarks>
public sealed class RewardEvidence(
    WordOsDbContext db, WordOsConfiguration config, StudentProgressService progress, DailyMissionSettingsStore missions)
{
    public async Task<Evidence?> ReadAsync(Guid userId, RewardSettings settings, DateTimeOffset now, CancellationToken ct)
    {
        var joined = await db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => (DateTimeOffset?)u.CreatedAt).FirstOrDefaultAsync(ct);
        if (joined is null) return null;

        // ── Words and skills ─────────────────────────────────────────────────
        var all = db.Words.IgnoreQueryFilters().AsNoTracking().Where(w => w.UserId == userId);
        var words = await all.Select(w => new { w.Id, w.Text, w.State, w.AddedAt, w.ActivatedAt, w.DeletedAt }).ToListAsync(ct);
        var byId = words.ToDictionary(w => w.Id);
        var passes = (await all.SelectMany(w => w.Events)
                .Where(e => e.Type == WordEventType.SkillPassed && e.Skill != null)
                .Select(e => new { e.WordId, Skill = e.Skill!.Value, e.CreatedAt }).ToListAsync(ct))
            .GroupBy(e => (e.WordId, e.Skill)).Select(g => g.MinBy(e => e.CreatedAt)!).ToList();

        // Deleting a word and adding it again starts a fresh journey, which is
        // the learner's right (ADR-071). It is not fresh evidence: the same
        // step on the same word is paid for once.
        var deleted = words.Where(w => w.DeletedAt is not null).ToLookup(w => w.Text.ToLowerInvariant());
        var passed = passes.Select(p => (p.WordId, p.Skill)).ToHashSet();
        bool Repeats(Guid wordId, Func<Guid, bool> didItToo)
        {
            var word = byId[wordId];
            return deleted[word.Text.ToLowerInvariant()].Any(d => d.Id != wordId && d.DeletedAt <= word.AddedAt && didItToo(d.Id));
        }
        var counted = passes.Where(p => !Repeats(p.WordId, d => passed.Contains((d, p.Skill)))).ToList();

        var mine = words.Where(w => w.State != WordState.Deleted).ToList();
        var activated = words.Where(w => w.ActivatedAt is not null
                                         && !Repeats(w.Id, d => byId[d].ActivatedAt is not null)).ToList();

        // ── Days and weeks ───────────────────────────────────────────────────
        var history = await progress.HistoryAsync(userId, ct);
        var days = history.Activities.GroupBy(a => config.ReportingDay(a.At))
            .ToDictionary(g => g.Key, g => g.Min(a => a.At));
        var weeks = days.GroupBy(d => IntelDataset.WeekOf(d.Key))
            .Where(g => g.Count() >= settings.ConsistentWeekDays)
            .ToDictionary(g => g.Key, g => g.Select(d => d.Value).Order().ElementAt(settings.ConsistentWeekDays - 1));

        var today = config.ReportingDay(now);
        var thisWeek = IntelDataset.WeekOf(today);
        var week = new ThisWeek(
            Days: days.Keys.Count(d => IntelDataset.WeekOf(d) == thisWeek),
            Needed: settings.ConsistentWeekDays,
            DaysLeft: thisWeek.AddDays(6).DayNumber - today.DayNumber + (days.ContainsKey(today) ? 0 : 1));

        // ── Missions, the weekly challenge and the film ──────────────────────
        var done = await db.DailyMissions.AsNoTracking()
            .Where(m => m.UserId == userId && m.Status == MissionStatus.Completed && m.CompletedAt != null)
            .Select(m => new { m.Id, At = m.CompletedAt!.Value }).ToListAsync(ct);
        var reviews = await db.WeeklyReviews.AsNoTracking()
            .Where(r => r.UserId == userId && r.IsComplete && r.CompletedAt != null
                        && (r.Purpose == ReviewPurpose.Weekly || r.Purpose == ReviewPurpose.Film))
            .Select(r => new { r.Purpose, At = r.CompletedAt!.Value }).ToListAsync(ct);
        var watched = await db.WeeklyFilms.AsNoTracking().Where(f => f.UserId == userId && f.WatchedAt != null)
            .Select(f => new { f.CycleStart, f.CycleEnd }).ToListAsync(ct);

        // One a week of each, however many times it is taken.
        Dictionary<DateOnly, DateTimeOffset> Weekly(ReviewPurpose purpose) => reviews
            .Where(r => r.Purpose == purpose)
            .Where(r => purpose != ReviewPurpose.Film || watched.Any(f =>
                config.ReportingDay(r.At) >= f.CycleStart && config.ReportingDay(r.At) <= f.CycleEnd.AddDays(1)))
            .GroupBy(r => IntelDataset.WeekOf(config.ReportingDay(r.At)))
            .ToDictionary(g => g.Key, g => g.Min(r => r.At));
        var challenges = Weekly(ReviewPurpose.Weekly);
        var films = Weekly(ReviewPurpose.Film);
        var closings = challenges.Concat(films).GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.Min(x => x.Value));
        var cycles = weeks.Where(w => closings.ContainsKey(w.Key))
            .Select(w => w.Value > closings[w.Key] ? w.Value : closings[w.Key]);

        IEnumerable<DateTimeOffset> Passed(SkillType skill) => counted.Where(p => p.Skill == skill).Select(p => p.CreatedAt);
        var facts = new RewardFacts(joined.Value, now, new Dictionary<RewardMetric, IEnumerable<DateTimeOffset>>
        {
            [RewardMetric.WordsAdded] = mine.Select(w => w.AddedAt),
            [RewardMetric.ActiveWords] = mine.Where(w => w.ActivatedAt is not null).Select(w => w.ActivatedAt!.Value),
            [RewardMetric.SkillsCompleted] = counted.Select(p => p.CreatedAt),
            [RewardMetric.ReadingPassed] = Passed(SkillType.Reading),
            [RewardMetric.ListeningPassed] = Passed(SkillType.Listening),
            [RewardMetric.SpeakingPassed] = Passed(SkillType.Speaking),
            [RewardMetric.SpellingPassed] = Passed(SkillType.Spelling),
            [RewardMetric.WritingPassed] = Passed(SkillType.Writing),
            [RewardMetric.LearningDays] = days.Values,
            [RewardMetric.ConsistentWeeks] = weeks.Values,
            [RewardMetric.WeeklyCycles] = cycles,
            [RewardMetric.DailyMissions] = done.Select(m => m.At),
            [RewardMetric.WeeklyReviews] = challenges.Values,
            [RewardMetric.FilmsCompleted] = films.Values,
        });

        static string Week(DateOnly start) => start.ToString("yyyy-MM-dd");
        List<EarnedXp> xp =
        [
            .. counted.Select(p => new EarnedXp(XpReason.SkillPassed, $"skill:{p.WordId:N}:{p.Skill.ToWire()}", p.CreatedAt)),
            .. activated.Select(w => new EarnedXp(XpReason.WordActivated, $"active:{w.Id:N}", w.ActivatedAt!.Value)),
            .. done.Select(m => new EarnedXp(XpReason.DailyMission, $"mission:{m.Id:N}", m.At)),
            .. challenges.Select(r => new EarnedXp(XpReason.WeeklyReview, $"review:{Week(r.Key)}", r.Value)),
            .. films.Select(f => new EarnedXp(XpReason.WeeklyFilm, $"film:{Week(f.Key)}", f.Value)),
            .. weeks.Select(w => new EarnedXp(XpReason.ConsistentWeek, $"week:{Week(w.Key)}", w.Value)),
        ];

        return new Evidence(facts, xp, week, (await missions.GetAsync(ct)).FilmEnabled);
    }
}
