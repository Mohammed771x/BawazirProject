using Microsoft.EntityFrameworkCore;
using WordOs.Api.Admin;
using WordOs.Api.Endpoints;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Rewards;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Rewards;

// ── The page, as the phone draws it ──────────────────────────────────────────
//
// A part the team has switched off is null, so the phone needs no rule about
// what to hide. Both languages are sent: these names are rows, not app text.

public sealed record Named(string Ar, string En);

public sealed record RequirementView(string Metric, int Value, int Target, bool Met);

public sealed record RankView(
    string Key, Named Name, int Look, string Color, int? Xp, bool Reached, DateTimeOffset? ReachedAt,
    IReadOnlyList<RequirementView> Requirements);

/// <param name="Progress">0 to 1 towards the next rank, over all it asks for.</param>
public sealed record LadderView(string? Current, string? Next, double? Progress, IReadOnlyList<RankView> Ranks);

public sealed record AchievementView(
    string Key, string Category, Named Title, Named Description, string Metric, int Value, int Target, int? Xp,
    DateTimeOffset? UnlockedAt, string? EndsOn);

public sealed record AchievementsView(int Unlocked, int Total, IReadOnlyList<AchievementView> Items);

/// <summary>What is still missing for a milestone, one metric at a time.</summary>
public sealed record Gap(string Metric, int Value, int Target, int Remaining);

/// <param name="Kind"><c>SHIELD</c>, <c>AVATAR</c> or <c>ACHIEVEMENT</c>.</param>
/// <param name="Share">0 to 1, how close it is.</param>
public sealed record MilestoneView(
    string Kind, string Key, Named Name, Named? Description, int Look, string? Color, string? Category, int? Xp,
    double Share, IReadOnlyList<Gap> Gaps);

public sealed record XpLine(string Reason, Named? Name, int Count, int Points, string Day, string? Campaign);

public sealed record XpRuleView(string Reason, int Points);

public sealed record XpView(int Total, int ThisWeek, IReadOnlyList<XpRuleView> Rules, IReadOnlyList<XpLine> Recent);

public sealed record CampaignView(string Key, Named Name, double Multiplier, string EndsOn, IReadOnlyList<string> Reasons);

/// <summary>What has been earned and not yet shown.</summary>
/// <param name="AsOf">Sent back once shown.</param>
/// <param name="First">
/// The learner's first sight of the system, with what they had already earned
/// in it. One summary, and not one celebration for each.
/// </param>
public sealed record CelebrationView(
    DateTimeOffset AsOf, bool First, int Xp, RankView? Shield, RankView? Avatar, IReadOnlyList<AchievementView> Achievements);

public sealed record JourneyTotals(int WordsAdded, int ActiveWords, int SkillsCompleted, int LearningDays);

public sealed record JourneyView(
    DateTimeOffset GeneratedAt, bool Enabled, JourneyTotals Totals, ThisWeek Week, XpView? Xp, LadderView? Avatar, LadderView? Shield,
    AchievementsView? Achievements, MilestoneView? NextMilestone, IReadOnlyList<MilestoneView> Upcoming,
    IReadOnlyList<CampaignView> Campaigns, CelebrationView? Celebration);

/// <summary>
/// Achievements, XP, shields and the avatar (ADR-151).
/// </summary>
/// <remarks>
/// <para><b>Worked out, never reported.</b> There is no "give me XP" call. Each
/// read compares what the learner has done with what they have been given, and
/// adds the difference. So a lesson finishes without waiting for a reward, a
/// reward missed by a crash is there on the next look, and a learner who was
/// here before the system existed gets what they had already earned.</para>
///
/// <para><b>Nothing is given twice.</b> Each grant names its source; a lock
/// makes one learner's requests take turns, and unique indexes stand behind
/// it.</para>
///
/// <para>It writes to its own four tables and the event log, and to nothing a
/// word, a skill or a gap is decided from.</para>
/// </remarks>
public sealed class RewardService(
    WordOsDbContext db, WordOsConfiguration config, RewardSettingsStore store, RewardEvidence evidence, TimeProvider clock)
{
    private static readonly RewardMetric[] FilmMetrics = [RewardMetric.FilmsCompleted];

    /// <summary>The database keeps microseconds; a moment that is compared with it later may hold no more.</summary>
    private DateTimeOffset Now()
    {
        var now = clock.GetUtcNow();
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
    }

    public async Task<JourneyView?> ReadAsync(Guid userId, CancellationToken ct)
    {
        var settings = await store.GetAsync(ct);
        await using var turn = await RowLock.AcquireAsync(db, "rewards", userId, ct);
        var now = Now();
        if (await evidence.ReadAsync(userId, settings, now, ct) is not { } known) return null;

        var definitions = await db.AchievementDefinitions.AsNoTracking().OrderBy(a => a.SortOrder).ThenBy(a => a.Key).ToListAsync(ct);
        var profile = await db.RewardProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct);
        var unlocked = await db.UserAchievements.AsNoTracking().Where(a => a.UserId == userId).ToListAsync(ct);
        var steps = await db.RewardSteps.AsNoTracking().Where(s => s.UserId == userId).ToListAsync(ct);

        if (settings.Enabled)
            profile = await GiveAsync(userId, settings, known, definitions, profile, unlocked, steps, now, ct);

        return await ViewAsync(userId, settings, known, definitions, profile, unlocked, steps, now, ct);
    }

    /// <summary>The phone has shown everything credited up to <paramref name="asOf"/>.</summary>
    public async Task SeenAsync(Guid userId, DateTimeOffset asOf, CancellationToken ct)
    {
        await using var turn = await RowLock.AcquireAsync(db, "rewards", userId, ct);
        if (await db.RewardProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct) is not { } profile) return;
        // A phone may not promise to have shown what has not happened yet.
        var now = Now();
        profile.Celebrated(asOf < now ? asOf : now);
        await db.SaveChangesAsync(ct);
    }

    // ── Giving ───────────────────────────────────────────────────────────────

    private static bool Offered(AchievementDefinition a, RewardSettings settings) => a.Active && settings.Offers(a.Category);

    private Standing Against(AchievementDefinition a, RewardFacts facts) => facts.Against(
        a.Metric, a.Threshold,
        a.StartsOn is { } from ? config.StartOf(from) : null,
        a.EndsOn is { } to ? config.StartOf(to.AddDays(1)) : null);

    private async Task<RewardProfile> GiveAsync(
        Guid userId, RewardSettings settings, Evidence known, IReadOnlyList<AchievementDefinition> definitions,
        RewardProfile? profile, List<UserAchievement> unlocked, List<RewardStep> steps, DateTimeOffset now, CancellationToken ct)
    {
        var first = profile is null;
        if (profile is null) db.RewardProfiles.Add(profile = RewardProfile.Start(userId, now));

        var paid = (await db.XpTransactions.AsNoTracking().Where(x => x.UserId == userId).Select(x => x.SourceKey).ToListAsync(ct)).ToHashSet();
        var given = 0;
        var news = false;
        void Pay(XpReason reason, string key, DateTimeOffset at, (int Points, int Base, string? Campaign)? worth)
        {
            if (!settings.XpEnabled || worth is not { Points: > 0 } w || !paid.Add(key)) return;
            db.XpTransactions.Add(XpTransaction.Grant(userId, reason, key, w.Points, w.Base, w.Campaign, at, now));
            given += w.Points;
            news = true;
        }
        (int, int, string?)? Own(int points) => settings.MilestoneXpEnabled ? (points, points, null) : null;
        void Record(string name, string key)
        {
            news = true;
            ServerEvents.Add(db, userId, name, now, props: new { key, backfill = first }, eventId: AnalyticsEventId.From(name, userId, key));
        }

        foreach (var x in known.Xp) Pay(x.Reason, x.Key, x.At, settings.Worth(x.Reason, config.ReportingDay(x.At)));

        var held = unlocked.ToDictionary(a => a.AchievementKey);
        foreach (var a in definitions.Where(a => Offered(a, settings)))
        {
            if (!held.TryGetValue(a.Key, out var mine))
            {
                if (Against(a, known.Facts).ReachedAt is not { } at) continue;
                mine = UserAchievement.Unlock(userId, a.Key, at, now);
                db.UserAchievements.Add(mine);
                unlocked.Add(mine);
                Record(AnalyticsEventNames.AchievementUnlocked, a.Key);
            }
            // Asked again for one already held: XP may have been off that day.
            Pay(XpReason.Achievement, $"achievement:{a.Key}", mine.UnlockedAt, Own(a.Xp));
        }

        void Climb(RewardTrack track, bool on, RewardRank[] ranks, XpReason reason, string eventName)
        {
            if (!on) return;
            foreach (var (rank, at) in RewardLadder.Climb(ranks, known.Facts))
            {
                if (!steps.Any(s => s.Track == track && s.RankKey == rank.Key))
                {
                    var step = RewardStep.Reach(userId, track, rank.Key, at, now);
                    db.RewardSteps.Add(step);
                    steps.Add(step);
                    // The stage everyone starts at is not something that happened.
                    if (rank.Requirements.Length > 0) Record(eventName, rank.Key);
                }
            }
            foreach (var rank in ranks.Where(r => r.Active))
                if (steps.FirstOrDefault(s => s.Track == track && s.RankKey == rank.Key) is { } reached)
                    Pay(reason, $"{track.ToWire().ToLowerInvariant()}:{rank.Key}", reached.ReachedAt, Own(rank.Xp));
        }
        Climb(RewardTrack.Shield, settings.ShieldsEnabled, settings.Shields, XpReason.Shield, AnalyticsEventNames.ShieldUpgraded);
        Climb(RewardTrack.Avatar, settings.AvatarEnabled, settings.AvatarStages, XpReason.Avatar, AnalyticsEventNames.AvatarEvolved);

        RewardStep? Top(RewardTrack track, RewardRank[] ranks) =>
            RewardLadder.Position(ranks, Reached(steps, track)).Current is { } top
                ? steps.First(s => s.Track == track && s.RankKey == top.Key) : null;
        var before = await db.XpTransactions.Where(x => x.UserId == userId).SumAsync(x => x.Points, ct);
        profile.Stand(before + given, Top(RewardTrack.Shield, settings.Shields), Top(RewardTrack.Avatar, settings.AvatarStages), now);

        // Someone who has just joined has nothing to be told about yet.
        if (first && !news) profile.Celebrated(now);

        await db.SaveChangesAsync(ct);
        return profile;
    }

    private static HashSet<string> Reached(IEnumerable<RewardStep> steps, RewardTrack track) =>
        steps.Where(s => s.Track == track).Select(s => s.RankKey).ToHashSet();

    // ── Showing ──────────────────────────────────────────────────────────────

    private async Task<JourneyView> ViewAsync(
        Guid userId, RewardSettings settings, Evidence known, IReadOnlyList<AchievementDefinition> definitions,
        RewardProfile? profile, IReadOnlyList<UserAchievement> unlocked, IReadOnlyList<RewardStep> steps, DateTimeOffset now, CancellationToken ct)
    {
        var facts = known.Facts;
        var today = config.ReportingDay(now);
        var showXp = settings is { Enabled: true, XpEnabled: true };
        int? Points(int xp) => showXp && settings.MilestoneXpEnabled && xp > 0 ? xp : null;

        var totals = new JourneyTotals(
            facts.Count(RewardMetric.WordsAdded), facts.Count(RewardMetric.ActiveWords),
            facts.Count(RewardMetric.SkillsCompleted), facts.Count(RewardMetric.LearningDays));
        if (!settings.Enabled)
            return new JourneyView(now, false, totals, known.Week, null, null, null, null, null, [], [], null);

        // ── The two ladders ──────────────────────────────────────────────────
        RequirementView Requires(Requirement r)
        {
            var s = facts.Against(r.Metric, r.Target);
            return new RequirementView(r.Metric.ToWire(), Math.Min(s.Value, s.Target), s.Target, s.Met);
        }
        RankView Rank(RewardRank r, RewardTrack track)
        {
            var step = steps.FirstOrDefault(s => s.Track == track && s.RankKey == r.Key);
            return new RankView(r.Key, new(r.NameAr, r.NameEn), r.Look, r.Color, Points(r.Xp), step is not null, step?.ReachedAt,
                r.Requirements.Select(Requires).ToList());
        }
        double Share(RewardRank r) => Math.Round(r.Requirements.Average(q => ShareOf(facts, q.Metric, q.Target, known.Week)), 4);
        LadderView? Ladder(bool on, RewardRank[] ranks, RewardTrack track)
        {
            if (!on) return null;
            var (current, next) = RewardLadder.Position(ranks, Reached(steps, track));
            return new LadderView(current?.Key, next?.Key, next is null ? null : Share(next),
                ranks.Where(r => r.Active).Select(r => Rank(r, track)).ToList());
        }
        var shield = Ladder(settings.ShieldsEnabled, settings.Shields, RewardTrack.Shield);
        var avatar = Ladder(settings.AvatarEnabled, settings.AvatarStages, RewardTrack.Avatar);

        // ── Achievements ─────────────────────────────────────────────────────
        var held = unlocked.ToDictionary(a => a.AchievementKey);
        AchievementView Achievement(AchievementDefinition a)
        {
            var s = Against(a, facts);
            var mine = held.GetValueOrDefault(a.Key);
            return new AchievementView(a.Key, a.Category.ToWire(), new(a.TitleAr, a.TitleEn), new(a.DescriptionAr, a.DescriptionEn),
                a.Metric.ToWire(), mine is null ? Math.Min(s.Value, s.Target) : s.Target, s.Target, Points(a.Xp), mine?.UnlockedAt,
                mine is null && a.EndsOn is { } end ? Date(end) : null);
        }
        // Nobody is shown a badge they can no longer earn, or one for a film
        // that is not being made.
        var open = definitions.Where(a => Offered(a, settings) && !held.ContainsKey(a.Key)
            && (a.StartsOn is null || a.StartsOn <= today) && Against(a, facts).Possible
            && (known.FilmOn || !FilmMetrics.Contains(a.Metric))).ToList();
        var shown = definitions.Where(a => Offered(a, settings) && (held.ContainsKey(a.Key) || open.Contains(a))).ToList();
        var achievements = settings.AchievementsEnabled
            ? new AchievementsView(shown.Count(a => held.ContainsKey(a.Key)), shown.Count, shown.Select(Achievement).ToList()) : null;

        // ── What comes next ──────────────────────────────────────────────────
        List<Gap> Gaps(IEnumerable<Requirement> asks) => asks.Select(q => (q.Metric, Standing: facts.Against(q.Metric, q.Target)))
            .Where(q => !q.Standing.Met)
            .Select(q => new Gap(q.Metric.ToWire(), q.Standing.Value, q.Standing.Target, q.Standing.Remaining)).ToList();
        MilestoneView? Next(LadderView? ladder, RewardRank[] ranks, string kind) =>
            ladder?.Next is { } key && ranks.First(r => r.Key == key) is var r
                ? new MilestoneView(kind, key, new(r.NameAr, r.NameEn), null, r.Look, r.Color, null, Points(r.Xp), Share(r), Gaps(r.Requirements))
                : null;
        var ahead = open
            // One step of each ladder: "20 words" is not news to someone at 3.
            .GroupBy(a => a.Metric).Select(g => g.MinBy(a => (a.Threshold, a.SortOrder))!)
            .Select(a =>
            {
                var s = Against(a, facts);
                var share = a.StartsOn is null && a.EndsOn is null ? ShareOf(facts, a.Metric, a.Threshold, known.Week) : s.Share;
                return (a.SortOrder, View: new MilestoneView("ACHIEVEMENT", a.Key, new(a.TitleAr, a.TitleEn), new(a.DescriptionAr, a.DescriptionEn),
                    0, null, a.Category.ToWire(), Points(a.Xp), Math.Round(share, 4), [new Gap(a.Metric.ToWire(), s.Value, s.Target, s.Remaining)]));
            })
            .Append((SortOrder: -1, View: Next(shield, settings.Shields, "SHIELD")!))
            .Append((SortOrder: 0, View: Next(avatar, settings.AvatarStages, "AVATAR")!))
            .Where(m => m.View is not null)
            // The nearest first. For someone with nothing yet everything is
            // equally far, and the order of the list decides: words come first.
            .OrderByDescending(m => m.View.Share)
            .ThenBy(m => m.View.Kind == "ACHIEVEMENT" ? 0 : 1).ThenBy(m => m.SortOrder)
            .Select(m => m.View).ToList();

        // ── XP ───────────────────────────────────────────────────────────────
        var campaigns = settings.CampaignsEnabled && showXp
            ? settings.Campaigns.Where(c => c.Active && c.From <= today && c.To >= today)
                .Select(c => new CampaignView(c.Key, new(c.NameAr, c.NameEn), c.Multiplier, Date(c.To), c.Reasons.Select(r => r.ToWire()).ToList())).ToList()
            : [];
        var xp = showXp ? await XpAsync(userId, settings, definitions, known.FilmOn, today, ct) : null;

        return new JourneyView(now, true, totals, known.Week, xp, avatar, shield, achievements,
            ahead.FirstOrDefault(), ahead.Skip(1).Take(settings.UpcomingCount).ToList(), campaigns,
            await CelebrationAsync(userId, profile, showXp, shield, avatar, shown.Where(a => held.ContainsKey(a.Key)).ToList(),
                held, steps, Achievement, now, ct));
    }

    /// <summary>
    /// How far along one demand is. A week in progress counts for the part of it
    /// that is done, so "two more days" reads as near and not as nothing yet.
    /// </summary>
    private static double ShareOf(RewardFacts facts, RewardMetric metric, int target, ThisWeek week)
    {
        var s = facts.Against(metric, target);
        if (s.Met || metric != RewardMetric.ConsistentWeeks || week.Days >= week.Needed) return s.Share;
        return Math.Min(1, (s.Value + (double)week.Days / week.Needed) / s.Target);
    }

    private async Task<XpView> XpAsync(
        Guid userId, RewardSettings settings, IReadOnlyList<AchievementDefinition> definitions, bool filmOn, DateOnly today, CancellationToken ct)
    {
        var weekStart = config.StartOf(IntelDataset.WeekOf(today));
        var mine = db.XpTransactions.AsNoTracking().Where(x => x.UserId == userId);
        var total = await mine.SumAsync(x => x.Points, ct);
        var week = await mine.Where(x => x.OccurredAt >= weekStart).SumAsync(x => x.Points, ct);
        var last = await mine.OrderByDescending(x => x.OccurredAt).ThenByDescending(x => x.Id).Take(80).ToListAsync(ct);

        Named? NameOf(XpTransaction x)
        {
            var key = x.SourceKey[(x.SourceKey.IndexOf(':') + 1)..];
            return x.Reason switch
            {
                XpReason.Achievement when definitions.FirstOrDefault(a => a.Key == key) is { } a => new(a.TitleAr, a.TitleEn),
                XpReason.Shield when settings.Shields.FirstOrDefault(r => r.Key == key) is { } r => new(r.NameAr, r.NameEn),
                XpReason.Avatar when settings.AvatarStages.FirstOrDefault(r => r.Key == key) is { } r => new(r.NameAr, r.NameEn),
                _ => null,
            };
        }
        // Five words passed in one lesson are one line, and not five.
        var recent = last.GroupBy(x => (Day: config.ReportingDay(x.OccurredAt), x.Reason, Name: NameOf(x), x.Campaign))
            .Take(12)
            .Select(g => new XpLine(g.Key.Reason.ToWire(), g.Key.Name, g.Count(), g.Sum(x => x.Points), Date(g.Key.Day),
                g.Key.Campaign is { } c ? settings.Campaigns.FirstOrDefault(k => k.Key == c)?.Key : null)).ToList();
        return new XpView(total, week,
            settings.Xp.Where(r => r is { Enabled: true, Points: > 0 } && (filmOn || r.Reason != XpReason.WeeklyFilm))
                .Select(r => new XpRuleView(r.Reason.ToWire(), r.Points)).ToList(),
            recent);
    }

    private async Task<CelebrationView?> CelebrationAsync(
        Guid userId, RewardProfile? profile, bool showXp, LadderView? shield, LadderView? avatar,
        IReadOnlyList<AchievementDefinition> mine, IReadOnlyDictionary<string, UserAchievement> held, IReadOnlyList<RewardStep> steps,
        Func<AchievementDefinition, AchievementView> view, DateTimeOffset now, CancellationToken ct)
    {
        if (profile is null) return null;
        var since = profile.CelebratedAt ?? DateTimeOffset.MinValue;
        var fresh = mine.Where(a => held[a.Key].CreatedAt > since).Select(view).ToList();
        // Two ranks at once is one step up to the higher of them.
        RankView? Risen(LadderView? ladder, RewardTrack track) =>
            ladder?.Current is { } key && steps.Any(s => s.Track == track && s.RankKey == key && s.CreatedAt > since)
            && ladder.Ranks.First(r => r.Key == key) is { Requirements.Count: > 0 } rank ? rank : null;
        var (shieldUp, avatarUp) = (Risen(shield, RewardTrack.Shield), Risen(avatar, RewardTrack.Avatar));
        var xp = showXp
            ? await db.XpTransactions.Where(x => x.UserId == userId && x.CreatedAt > since).SumAsync(x => x.Points, ct) : 0;

        return fresh.Count == 0 && shieldUp is null && avatarUp is null && xp == 0
            ? null
            : new CelebrationView(now, First: profile.CelebratedAt is null, xp, shieldUp, avatarUp, fresh);
    }

    private static string Date(DateOnly day) => day.ToString("yyyy-MM-dd");
}
