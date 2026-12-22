using System.Linq.Expressions;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WordOs.Domain.Common;
using WordOs.Domain.Notifications;
using WordOs.Domain.Review;
using WordOs.Domain.Sessions;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Notifications;

/// <summary>
/// Connects a notification to the learning it led to (ADR-147).
/// </summary>
/// <remarks>
/// <para>Decided here and not by the phone. The server knows which notification
/// was opened last and when, so nothing has to be carried from the tap to the
/// lesson, and an app killed in between loses nothing.</para>
///
/// <para>An activity is credited to one notification: the last one opened
/// within the attribution window before it. Whether it was the activity that
/// notification asked for is recorded beside it (<c>intended</c>).</para>
///
/// <para>These add to the unit of work and do not save. A lesson and the note
/// of what led to it are stored together or not at all.</para>
/// </remarks>
public sealed class NotificationAttribution(
    WordOsDbContext db, NotificationSettingsStore store, TimeProvider clock)
{
    public async Task StartedAsync(SkillSession session, CancellationToken ct)
    {
        if (session.NotificationId is not null || session.IsComplete) return;
        var activity = session.DailyMissionId is null ? NotificationActivity.Skill : NotificationActivity.Reinforcement;
        if (await StartedAsync(session.UserId, session.Id, activity, session.Skill, session.StartedAt, ct) is { } id)
            session.CameFrom(id);
    }

    public async Task StartedAsync(WeeklyReview review, CancellationToken ct)
    {
        if (review.NotificationId is not null || review.IsComplete) return;
        if (await StartedAsync(review.UserId, review.Id, ActivityOf(review), null, review.StartedAt, ct) is { } id)
            review.CameFrom(id);
    }

    /// <param name="subjectId">The session, review or film.</param>
    /// <param name="begunAt">
    /// When it was first begun. Earlier than the tap, it was resumed: an
    /// exercise left open yesterday and picked up from a notification.
    /// </param>
    public async Task<Guid?> StartedAsync(
        Guid userId, Guid subjectId, NotificationActivity activity, SkillType? skill, DateTimeOffset begunAt,
        CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var since = now.AddHours(-(await store.GetAsync(ct)).AttributionHours);
        var opened = await db.NotificationLogs.AsNoTracking()
            .Where(n => n.UserId == userId && n.OpenedAt != null && n.OpenedAt >= since)
            .OrderByDescending(n => n.OpenedAt)
            .FirstOrDefaultAsync(ct);
        if (opened is null || await StartOfAsync(subjectId, ct) is not null) return null;

        Start(opened, subjectId, activity, skill, resumed: begunAt < opened.OpenedAt, now);
        return opened.Id;
    }

    /// <summary>It was finished, if a notification led to it.</summary>
    public async Task CompletedAsync(Guid subjectId, CancellationToken ct)
    {
        if (await StartOfAsync(subjectId, ct) is not { } started) return;
        await CompleteAsync(started.NotificationId, started.UserId, subjectId, started.EventProperties, clock.GetUtcNow(), ct);
    }

    /// <summary>
    /// The tap was reported after the lesson it led to had begun, or been
    /// picked up again — a phone that was offline, or simply quicker than its
    /// own report, which on a cold start it usually is.
    /// </summary>
    public async Task LinkEarlierAsync(NotificationLog opened, CancellationToken ct)
    {
        var from = opened.OpenedAt!.Value;
        var until = from.AddHours((await store.GetAsync(ct)).AttributionHours);

        foreach (var s in await db.SkillSessions
                     .Where(s => s.UserId == opened.UserId && s.NotificationId == null
                                 && ((s.StartedAt >= from && s.StartedAt <= until)
                                     || (s.ResumedAt >= from && s.ResumedAt <= until))).ToListAsync(ct))
        {
            if (await StartOfAsync(s.Id, ct) is not null) continue;
            var e = Start(opened, s.Id,
                s.DailyMissionId is null ? NotificationActivity.Skill : NotificationActivity.Reinforcement, s.Skill,
                resumed: s.StartedAt < from, s.StartedAt < from ? s.ResumedAt!.Value : s.StartedAt);
            s.CameFrom(opened.Id);
            if (s.CompletedAt is { } done) await CompleteAsync(opened.Id, s.UserId, s.Id, e.EventProperties, done, ct);
        }

        foreach (var r in await db.WeeklyReviews
                     .Where(r => r.UserId == opened.UserId && r.NotificationId == null
                                 && r.StartedAt >= from && r.StartedAt <= until).ToListAsync(ct))
        {
            if (await StartOfAsync(r.Id, ct) is not null) continue;
            var e = Start(opened, r.Id, ActivityOf(r), null, resumed: false, r.StartedAt);
            r.CameFrom(opened.Id);
            if (r.CompletedAt is { } done) await CompleteAsync(opened.Id, r.UserId, r.Id, e.EventProperties, done, ct);
        }
    }

    /// <summary>Saved, or added earlier in this same request.</summary>
    private async Task<NotificationEvent?> StartOfAsync(Guid subjectId, CancellationToken ct) =>
        db.NotificationEvents.Local.FirstOrDefault(IsStart(subjectId).Compile())
        ?? await db.NotificationEvents.AsNoTracking().FirstOrDefaultAsync(IsStart(subjectId), ct);

    private static Expression<Func<NotificationEvent, bool>> IsStart(Guid subjectId) =>
        e => e.SubjectId == subjectId && e.EventType == NotificationEventType.PracticeStarted;

    private NotificationEvent Start(
        NotificationLog opened, Guid subjectId, NotificationActivity activity, SkillType? skill, bool resumed,
        DateTimeOffset at)
    {
        var e = NotificationEvent.Record(opened.Id, opened.UserId, NotificationEventType.PracticeStarted, at, subjectId,
            JsonSerializer.Serialize(new
            {
                activity = activity.ToWire(),
                skill = skill?.ToWire(),
                intended = opened.Situation.Asks(opened.RelatedSkill, activity, skill),
                resumed,
            }));
        db.NotificationEvents.Add(e);
        return e;
    }

    private async Task CompleteAsync(
        Guid notificationId, Guid userId, Guid subjectId, string? properties, DateTimeOffset at, CancellationToken ct)
    {
        var id = NotificationEvent.IdOf(NotificationEventType.PracticeCompleted, notificationId, subjectId);
        if (await db.NotificationEvents.AsNoTracking().AnyAsync(e => e.Id == id, ct)) return;
        db.NotificationEvents.Add(NotificationEvent.Record(
            notificationId, userId, NotificationEventType.PracticeCompleted, at, subjectId, properties));
    }

    private static NotificationActivity ActivityOf(WeeklyReview review) => review.Purpose switch
    {
        ReviewPurpose.Practice => NotificationActivity.ReviewPractice,
        ReviewPurpose.Reinforcement => NotificationActivity.Reinforcement,
        ReviewPurpose.Film => NotificationActivity.FilmReview,
        _ => NotificationActivity.WeeklyReview,
    };
}
