using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json;
using WordOs.Api.Admin;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Sessions;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Endpoints;

/// <summary>
/// What the phone saw and the server could not (ADR-125).
/// </summary>
/// <remarks>
/// Telemetry, not state. Nothing here is read back by a learner-facing
/// endpoint, nothing here moves a word, and a batch that fails to arrive costs
/// a chart a data point and nothing else — which is why the phone sends it
/// fire-and-forget and why rule R1 is untouched: the client reports what the
/// learner did, it does not decide anything about it.
///
/// Delivery is at-least-once and storage is exactly-once (ADR-143): the phone
/// keeps a batch until it is acknowledged and may send it again, and an event
/// already stored is counted in <c>duplicates</c> and skipped.
/// </remarks>
public static class EventEndpoints
{
    /// <summary>Most events one request may carry.</summary>
    public const int MaxBatch = 50;

    public sealed record ClientEventDto(
        [property: Required, StringLength(48)] string Name,
        DateTimeOffset? At = null,
        [property: StringLength(64)] string? AppSessionId = null,
        Guid? SessionId = null,
        Guid? WordId = null,
        [property: StringLength(16)] string? Skill = null,
        int? Attempt = null,
        [property: StringLength(16)] string? Result = null,
        int? DurationMs = null,
        [property: StringLength(8)] string? Level = null,
        [property: StringLength(48)] string? Screen = null,
        JsonElement? Props = null,
        Guid? EventId = null);

    public sealed record EventBatchRequest(
        [property: Required] IReadOnlyList<ClientEventDto> Events,
        [property: StringLength(32)] string? AppVersion = null,
        [property: StringLength(16)] string? Platform = null,
        DateTimeOffset? SentAt = null);

    /// <summary>The unique index on <c>EventId</c>.</summary>
    public const string EventIdIndex = "IX_analytics_events_EventId";

    public static IEndpointRouteBuilder MapEventEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/events", IngestAsync)
            .RequireAuthorization()
            .WithTags("Events");

        return app;
    }

    private static async Task<IResult> IngestAsync(
        EventBatchRequest request,
        ClaimsPrincipal principal,
        WordOsDbContext db,
        IOptions<AdminIntelOptions> options,
        TimeProvider clock,
        CancellationToken ct)
    {
        var userId = principal.UserId();
        if (userId is null) return Results.Unauthorized();

        var timeout = TimeSpan.FromMinutes(options.Value.SessionTimeoutMinutes);

        // The phone is told the one session timeout rather than holding its own
        // (rule R3), so it and the admin area cut sessions at the same gap.
        IResult Receipt(int accepted, int duplicates, int rejected) => Results.Ok(new
        {
            accepted,
            duplicates,
            rejected,
            sessionTimeoutMinutes = options.Value.SessionTimeoutMinutes,
        });

        if (request.Events is null || request.Events.Count == 0) return Receipt(0, 0, 0);

        if (request.Events.Count > MaxBatch)
            return Problems.BadRequest(
                "BATCH_TOO_LARGE", $"Send at most {MaxBatch} events at a time.");

        var now = clock.GetUtcNow();

        // An id that belongs to another learner is dropped from the event, not
        // stored (ADR-137): it cannot reveal anything, but every per-word or
        // per-session figure in the admin area would count it against the
        // wrong learner's word. An id that matches nothing is kept — an
        // abandoned session's row is gone by the time the phone's batch for it
        // arrives, and the event still belongs to it.
        var wordIds = request.Events.Select(e => e.WordId).OfType<Guid>().Distinct().ToList();
        var sessionIds = request.Events.Select(e => e.SessionId).OfType<Guid>().Distinct().ToList();
        var foreignWords = wordIds.Count == 0 ? [] : (await db.Words.IgnoreQueryFilters()
            .Where(w => wordIds.Contains(w.Id) && w.UserId != userId)
            .Select(w => w.Id).ToListAsync(ct)).ToHashSet();
        var foreignSessions = sessionIds.Count == 0 ? [] : (await db.SkillSessions
            .Where(x => sessionIds.Contains(x.Id) && x.UserId != userId)
            .Select(x => x.Id).ToListAsync(ct)).ToHashSet();

        var rejected = 0;
        var duplicates = 0;
        var batch = new List<AnalyticsEvent>();

        foreach (var e in request.Events)
        {
            // Installed builds still send the names ADR-143 replaced.
            var name = AnalyticsEventNames.Canonical(e.Name);

            // Unknown names, and names only the server may write, are dropped
            // rather than refusing the batch: one stale event from an old build
            // must not cost the other forty-nine.
            if (!AnalyticsEventNames.ClientNames.Contains(name))
            {
                rejected++;
                continue;
            }

            var at = OccurredAt(e.At, request.SentAt, now);
            var props = PropsOf(e.Props);

            batch.Add(AnalyticsEvent.Create(
                userId.Value, name, AnalyticsSource.Client, at, now,
                appSessionId: e.AppSessionId,
                sessionId: e.SessionId is { } sid && foreignSessions.Contains(sid) ? null : e.SessionId,
                wordId: e.WordId is { } wid && foreignWords.Contains(wid) ? null : e.WordId,
                skill: Enum.TryParse<SkillType>(e.Skill, ignoreCase: true, out var skill)
                       && Enum.IsDefined(skill) ? skill : null,
                attempt: e.Attempt,
                result: e.Result,
                durationMs: e.DurationMs,
                contentLevel: e.Level,
                screen: e.Screen,
                appVersion: request.AppVersion,
                platform: request.Platform,
                propsJson: props,
                eventId: IdOf(e, userId.Value, name, props)));
        }

        batch = await WithoutEchoedOpensAsync(db, userId.Value, request.Events, batch, timeout, ct);
        duplicates = request.Events.Count - rejected - batch.Count;

        // The index is what guarantees it; the look beforehand is what makes a
        // repeated batch ordinary rather than an error. Two copies arriving at
        // once can both pass the look, so the loser looks again.
        for (var attempt = 0; ; attempt++)
        {
            var ids = batch.Select(e => e.EventId).ToList();
            var stored = (await db.AnalyticsEvents.AsNoTracking()
                .Where(e => ids.Contains(e.EventId)).Select(e => e.EventId).ToListAsync(ct)).ToHashSet();
            var fresh = batch.DistinctBy(e => e.EventId).Where(e => !stored.Contains(e.EventId)).ToList();

            db.AnalyticsEvents.AddRange(fresh);
            try
            {
                await db.SaveChangesAsync(ct);
                return Receipt(fresh.Count, duplicates + batch.Count - fresh.Count, rejected);
            }
            catch (DbUpdateException ex) when (attempt < 3 && UniqueViolation.On(ex, EventIdIndex))
            {
                db.ChangeTracker.Clear();
            }
        }
    }

    /// <summary>When it happened, by the best clock available.</summary>
    /// <remarks>
    /// A phone's clock can be anything. A build that says what its clock read
    /// as it sent the batch (<paramref name="sentAt"/>) lets the difference be
    /// taken out, so an event held back while offline keeps its real time.
    /// Older builds are believed within a day of the server — batching and
    /// short offline use — and beyond that the arrival time is the better guess.
    /// </remarks>
    private static DateTimeOffset OccurredAt(DateTimeOffset? claimed, DateTimeOffset? sentAt, DateTimeOffset now)
    {
        if (claimed is not { } at) return now;

        if (sentAt is { } sent)
        {
            var age = sent - at;
            return age >= TimeSpan.Zero && age < TimeSpan.FromDays(30) ? now - age : now;
        }

        return (now - at).Duration() < TimeSpan.FromDays(1) ? at.ToUniversalTime() : now;
    }

    /// <summary>The event's identity: the phone's, or one read off the event itself.</summary>
    /// <remarks>
    /// A session starts once and ends once however often a phone says so, so
    /// those two are named by the session. A build from before ADR-143 sends no
    /// id; the same event repeated by a resend is identical to the
    /// millisecond, so its contents are its name.
    /// </remarks>
    private static Guid? IdOf(ClientEventDto e, Guid userId, string name, string? props)
    {
        if (name is AnalyticsEventNames.SessionStart or AnalyticsEventNames.SessionEnd && e.AppSessionId is { } session)
            return AnalyticsEventId.From(name, userId, session);

        if (e.EventId is not null) return e.EventId;

        return e.At is null ? null : AnalyticsEventId.From(name, userId, e.At.Value.ToUnixTimeMilliseconds(),
            e.AppSessionId ?? "", e.SessionId?.ToString() ?? "", e.WordId?.ToString() ?? "",
            e.DurationMs?.ToString() ?? "", props ?? "");
    }

    /// <summary>
    /// Drops the app opens an installed older build repeats without ever
    /// having left the screen.
    /// </summary>
    /// <remarks>
    /// Those builds reported <c>app_opened</c> whenever the app regained focus
    /// — after the notification shade, a permission dialog, the app switcher —
    /// and a phone with notifications refused could do it in a loop. An open
    /// with no background since the last one is that, not a visit. The builds
    /// that send an event id report only real opens and are taken at their word.
    /// The same rule reads the history: <see cref="AppUsage"/>.
    /// </remarks>
    private static async Task<List<AnalyticsEvent>> WithoutEchoedOpensAsync(
        WordOsDbContext db, Guid userId, IReadOnlyList<ClientEventDto> sent,
        List<AnalyticsEvent> batch, TimeSpan timeout, CancellationToken ct)
    {
        if (sent.Any(e => e.EventId is not null)
            || batch.All(e => e.Name != AnalyticsEventNames.AppOpen)) return batch;

        var first = batch.Min(e => e.OccurredAt);
        var last = await db.AnalyticsEvents.AsNoTracking()
            .Where(e => e.UserId == userId && e.OccurredAt <= first && e.OccurredAt > first - timeout
                        && (e.Name == AnalyticsEventNames.AppOpen || e.Name == AnalyticsEventNames.AppBackground))
            .OrderByDescending(e => e.OccurredAt).ThenByDescending(e => e.Id)
            .FirstOrDefaultAsync(ct);

        var openSince = last?.Name == AnalyticsEventNames.AppOpen ? last.OccurredAt : (DateTimeOffset?)null;
        var kept = new List<AnalyticsEvent>();
        foreach (var e in batch.OrderBy(e => e.OccurredAt))
        {
            if (e.Name == AnalyticsEventNames.AppBackground) openSince = null;
            if (e.Name == AnalyticsEventNames.AppOpen)
            {
                if (openSince is { } since && e.OccurredAt - since < timeout) continue;
                openSince = e.OccurredAt;
            }
            kept.Add(e);
        }
        return kept;
    }

    /// <summary>
    /// Keeps a props object only if it is a flat object of scalars.
    /// </summary>
    /// <remarks>
    /// Nested documents and arrays are how free text and whole payloads creep
    /// into a telemetry table; a flat map of flags and numbers is all any event
    /// here needs.
    /// </remarks>
    private static string? PropsOf(JsonElement? props)
    {
        if (props is not { ValueKind: JsonValueKind.Object } obj) return null;

        var flat = new Dictionary<string, object?>();
        foreach (var p in obj.EnumerateObject().Take(16))
        {
            if (p.Name.Length > 32) continue;
            flat[p.Name] = p.Value.ValueKind switch
            {
                JsonValueKind.String => p.Value.GetString() is { } s && s.Length <= 64 ? s : null,
                JsonValueKind.Number => p.Value.TryGetDouble(out var d) ? d : null,
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => null,
            };
        }

        var json = JsonSerializer.Serialize(flat.Where(kv => kv.Value is not null)
            .ToDictionary(kv => kv.Key, kv => kv.Value));
        return json.Length <= AnalyticsEvent.MaxPropsLength ? json : null;
    }
}

/// <summary>
/// Which app, and which of its sessions, the current request came from.
/// </summary>
/// <remarks>
/// Read from headers by one small middleware and ambient from there, so every
/// server event carries its session, version and platform without each of a
/// dozen endpoints having to pass them on. Telemetry only: nothing is decided
/// or authorised by it, and an old build that sends nothing leaves it empty.
/// </remarks>
/// <param name="UtcOffsetMinutes">
/// How far ahead of UTC the phone's clock is, so "today" can be the learner's.
/// The one part of this that anything is decided by, and only which calendar
/// day a daily mission belongs to (ADR-145) or a weekly report closes (ADR-149).
/// </param>
public sealed record RequestOrigin(string? AppSessionId, string? AppVersion, string? Platform, int? UtcOffsetMinutes = null)
{
    public const string SessionHeader = "X-WordOS-Session";
    public const string VersionHeader = "X-WordOS-Version";
    public const string PlatformHeader = "X-WordOS-Platform";
    public const string UtcOffsetHeader = "X-WordOS-Utc-Offset";

    /// <summary>The offsets that exist on a map, in minutes: UTC−12 to UTC+14.</summary>
    private static int? OffsetOf(string? header) =>
        int.TryParse(header, System.Globalization.NumberStyles.AllowLeadingSign,
            System.Globalization.CultureInfo.InvariantCulture, out var m) && m is >= -720 and <= 840 ? m : null;

    private static readonly AsyncLocal<RequestOrigin?> Ambient = new();

    public static RequestOrigin? Current => Ambient.Value;

    public static IApplicationBuilder Use(IApplicationBuilder app) => app.Use((context, next) =>
    {
        var headers = context.Request.Headers;
        string? Read(string name) => headers.TryGetValue(name, out var v) && v.ToString() is { Length: > 0 and <= 64 } s ? s : null;
        Ambient.Value = new RequestOrigin(Read(SessionHeader), Read(VersionHeader), Read(PlatformHeader),
            OffsetOf(Read(UtcOffsetHeader)));
        return next(context);
    });
}

/// <summary>
/// The server's half of the event log: learning transitions, attempts and AI
/// judgements (ADR-125, ADR-143).
/// </summary>
/// <remarks>
/// Added to the same unit of work as the change it describes, so an answer and
/// the record of it are saved together or not at all — and so a second copy of
/// the same answer, refused by the event's unique id, takes its whole change
/// back with it.
/// </remarks>
public static class ServerEvents
{
    public static AnalyticsEvent Add(
        WordOsDbContext db,
        Guid userId,
        string name,
        DateTimeOffset now,
        Guid? sessionId = null,
        Guid? wordId = null,
        SkillType? skill = null,
        int? attempt = null,
        bool? passed = null,
        int? durationMs = null,
        CefrLevel? level = null,
        object? props = null,
        Guid? eventId = null)
    {
        var origin = RequestOrigin.Current;
        var e = AnalyticsEvent.Create(
            userId, name, AnalyticsSource.Server, now, now,
            appSessionId: origin?.AppSessionId,
            sessionId: sessionId,
            wordId: wordId,
            skill: skill,
            attempt: attempt,
            result: passed switch { true => "pass", false => "fail", null => null },
            durationMs: durationMs,
            contentLevel: level?.ToWire(),
            appVersion: origin?.AppVersion,
            platform: origin?.Platform,
            propsJson: props is null ? null : JsonSerializer.Serialize(props, Json),
            eventId: eventId);
        db.AnalyticsEvents.Add(e);
        return e;
    }

    /// <summary>
    /// Records something that happens once in the life of its subject: a word
    /// added or activated, an exercise opened, a learning session begun.
    /// </summary>
    /// <remarks>
    /// Looked up first, so that a second occurrence is skipped rather than
    /// failing the learner's request. Analytics may lose a line; a learner may
    /// not lose a lesson. The unique index stands behind it for two requests
    /// at the same instant.
    /// </remarks>
    public static async Task AddOnceAsync(
        WordOsDbContext db, Guid userId, string name, object subject, DateTimeOffset now, CancellationToken ct,
        Guid? sessionId = null, Guid? wordId = null, SkillType? skill = null, int? attempt = null,
        bool? passed = null, int? durationMs = null, CefrLevel? level = null, object? props = null)
    {
        var id = AnalyticsEventId.From(name, subject);
        if (db.AnalyticsEvents.Local.Any(e => e.EventId == id)
            || await db.AnalyticsEvents.AsNoTracking().AnyAsync(e => e.EventId == id, ct)) return;

        Add(db, userId, name, now, sessionId, wordId, skill, attempt, passed, durationMs, level, props, id);
    }

    /// <summary>
    /// One answer handed in, at any skill — and, when it is the first of its
    /// exercise, the moment a learning session begins.
    /// </summary>
    /// <param name="question">What was answered: the item, or the turn of a conversation.</param>
    /// <param name="attempt">Which attempt at <i>that question</i>, from 1.</param>
    /// <param name="answersSoFar">Answers this session holds, this one included.</param>
    /// <remarks>
    /// Opening a lesson is not learning; answering in it is (ADR-143). So the
    /// session begins here and not where the content was generated.
    /// </remarks>
    public static void Attempt(
        WordOsDbContext db, SkillSession session, object question, Guid? wordId, int attempt, int answersSoFar,
        bool? passed, int? durationMs, DateTimeOffset now, object? props = null)
    {
        Add(db, session.UserId, AnalyticsEventNames.SkillAttemptSubmitted, now,
            sessionId: session.Id, wordId: wordId, skill: session.Skill, attempt: attempt,
            passed: passed, durationMs: durationMs, level: LevelOf(session), props: props,
            eventId: AnalyticsEventId.From(AnalyticsEventNames.SkillAttemptSubmitted, session.Id, question, attempt));

        if (answersSoFar == 1)
            LearningStarted(db, session.UserId, session.Id, session.Skill, "skill", session.IsPractice, now, LevelOf(session));
    }

    public static void LearningStarted(
        WordOsDbContext db, Guid userId, Guid sessionId, SkillType? skill, string kind, bool practice,
        DateTimeOffset now, CefrLevel? level = null) =>
        Add(db, userId, AnalyticsEventNames.LearningSessionStarted, now,
            sessionId: sessionId, skill: skill, level: level, props: new { kind, practice },
            eventId: AnalyticsEventId.From(AnalyticsEventNames.LearningSessionStarted, sessionId));

    /// <summary>
    /// A learning session finished or was walked away from. Says nothing when
    /// nothing was ever answered — that session never began.
    /// </summary>
    /// <remarks>
    /// The duration is the time between the session's own events, leaving out
    /// any gap longer than the session timeout: an exercise opened in the
    /// morning and finished at night did not take the day.
    /// </remarks>
    public static async Task LearningEndedAsync(
        WordOsDbContext db, Guid userId, Guid sessionId, SkillType? skill, string kind, bool practice,
        string outcome, DateTimeOffset openedAt, DateTimeOffset now, TimeSpan timeout, CancellationToken ct,
        CefrLevel? level = null)
    {
        var times = await db.AnalyticsEvents.AsNoTracking()
            .Where(e => e.SessionId == sessionId && e.UserId == userId)
            .Select(e => new { e.Name, e.OccurredAt }).ToListAsync(ct);
        if (times.All(t => t.Name != AnalyticsEventNames.LearningSessionStarted)) return;

        await AddOnceAsync(db, userId, AnalyticsEventNames.LearningSessionEnded, sessionId, now, ct,
            sessionId: sessionId, skill: skill, level: level,
            durationMs: (int)Math.Min(int.MaxValue, AppUsage.ActiveTime(
                times.Select(t => t.OccurredAt).Append(openedAt).Append(now), timeout).TotalMilliseconds),
            props: new { kind, practice, outcome });
    }

    private static CefrLevel? LevelOf(SkillSession s) =>
        s.Skill == SkillType.Spelling ? null : s.LevelUsed;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
}
