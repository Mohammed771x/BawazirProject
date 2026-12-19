using WordOs.Domain.Analytics;

namespace WordOs.Api.Admin;

/// <summary>One application session: a run of activity with no gap as long as the timeout.</summary>
/// <param name="Phone">Whether the phone reported any of it, or it is known only from what the server saw.</param>
public sealed record AppSession(DateTimeOffset From, DateTimeOffset To, int Opens, bool Phone);

/// <summary>
/// One learner's use of the application, read from the event log — the only
/// definition of an app open, an app session and App Time (ADR-143).
/// </summary>
/// <remarks>
/// Derived rather than counted, because the log holds years of builds. Those
/// before ADR-143 reported an open every time the app regained <i>focus</i> —
/// after the notification shade, a permission dialog, the app switcher — and
/// gave each one a new session id, so counting rows counts glances. Here:
///
/// <list type="bullet">
/// <item>an <b>open</b> is an arrival in the foreground: the first there is,
/// one after a background, or one after a silence as long as the timeout. Any
/// other is an echo of the open already counted;</item>
/// <item>a <b>session</b> ends when nothing happens for the session timeout
/// (<see cref="AdminIntelOptions.SessionTimeoutMinutes"/>). Leaving to answer a
/// message and coming back is the same visit. Events the phone put in one
/// session stay in one, however long the learner read without touching it;</item>
/// <item><b>App Time</b> is the time between an open and its background, or the
/// last thing seen when the background was never reported.</item>
/// </list>
/// </remarks>
public sealed class AppUsage
{
    public required IReadOnlyList<DateTimeOffset> Opens { get; init; }

    /// <summary>Rows named <c>app_open</c> that were not arrivals.</summary>
    public required IReadOnlyList<AnalyticsEvent> EchoedOpens { get; init; }

    public required IReadOnlyList<AppSession> Sessions { get; init; }

    /// <summary>When the app was on screen.</summary>
    public required IReadOnlyList<(DateTimeOffset From, DateTimeOffset To)> OnScreen { get; init; }

    /// <summary>When it was known to be in the background, between two times on screen.</summary>
    public required IReadOnlyList<(DateTimeOffset From, DateTimeOffset To)> Away { get; init; }

    public static readonly AppUsage None = new() { Opens = [], EchoedOpens = [], Sessions = [], OnScreen = [], Away = [] };

    public static AppUsage Of(IEnumerable<AnalyticsEvent> events, TimeSpan timeout)
    {
        var opens = new List<DateTimeOffset>();
        var echoes = new List<AnalyticsEvent>();
        var onScreen = new List<(DateTimeOffset, DateTimeOffset)>();
        var away = new List<(DateTimeOffset, DateTimeOffset)>();
        var sessions = new List<AppSession>();

        DateTimeOffset? here = null, leftAt = null, last = null;
        var counted = false; // whether an app_open has been counted for this time on screen
        string? lastId = null;

        foreach (var e in events.Where(AnalyticsEventNames.IsLearnerAction)
                     .OrderBy(e => e.OccurredAt).ThenBy(e => e.Id))
        {
            var at = e.OccurredAt;
            var sameVisit = e.AppSessionId is not null && e.AppSessionId == lastId;
            var silent = last is null || at - last.Value >= timeout;
            var phone = e.Source == AnalyticsSource.Client;
            var opened = false;

            // Killed without a word: it was on screen until the last thing seen.
            if (silent && !sameVisit && here is { } abandoned)
            {
                onScreen.Add((abandoned, last!.Value));
                here = null;
            }

            void Arrive(DateTimeOffset when)
            {
                if (leftAt is { } left) away.Add((left, when));
                leftAt = null;
                here = when;
                counted = false;
            }

            switch (e.Name)
            {
                case AnalyticsEventNames.AppOpen:
                    // "cold" is sent only by builds that report real opens.
                    if (here is not null && counted && IntelMetrics.Prop<bool?>(e, "cold") is null)
                    {
                        echoes.Add(e);
                        break;
                    }
                    if (here is { } before && counted)
                    {
                        onScreen.Add((before, last!.Value));
                        here = null;
                    }
                    if (here is null) Arrive(at);
                    opens.Add(at);
                    counted = opened = true;
                    break;

                case AnalyticsEventNames.AppBackground:
                    var from = here ?? (leftAt is null && e.DurationMs is { } ms ? at.AddMilliseconds(-ms) : null);
                    if (from is { } f) onScreen.Add((f, at));
                    here = null;
                    leftAt = at;
                    break;

                // Something done on the screen is proof the app was on it. The
                // older builds reported no open on a cold start, and without
                // this a learner who came back that way stayed "away" until
                // the next one — and lost the lesson they did meanwhile.
                case var _ when phone && here is null:
                    var began = e.Name == AnalyticsEventNames.ScreenLeft && e.DurationMs is { } open ? at.AddMilliseconds(-open) : at;
                    Arrive(leftAt is { } l && began <= l ? at : began);
                    break;
            }

            if (sessions.Count == 0 || (silent && !sameVisit))
                sessions.Add(new AppSession(at, at, opened ? 1 : 0, phone));
            else
                sessions[^1] = sessions[^1] with
                {
                    To = at,
                    Opens = sessions[^1].Opens + (opened ? 1 : 0),
                    Phone = sessions[^1].Phone || phone,
                };

            last = at;
            lastId = e.AppSessionId ?? lastId;
        }

        if (here is { } still) onScreen.Add((still, last!.Value));

        return new AppUsage { Opens = opens, EchoedOpens = echoes, Sessions = sessions, OnScreen = onScreen, Away = away };
    }

    /// <summary>App Time inside a window, in milliseconds.</summary>
    public double OnScreenMs(IntelPeriod period) => Overlap(OnScreen, period.From, period.To);

    /// <summary>How much of a lesson's time was really in front of the learner.</summary>
    /// <remarks>
    /// Only an absence that began during it counts against it: the lesson was
    /// opened on the screen, so one from before was over by then.
    /// </remarks>
    public double PresentMs(DateTimeOffset from, DateTimeOffset to) =>
        Math.Max(0, (to - from).TotalMilliseconds - Overlap(Away.Where(a => a.From >= from), from, to));

    private static double Overlap(IEnumerable<(DateTimeOffset From, DateTimeOffset To)> spans, DateTimeOffset from, DateTimeOffset to)
    {
        double total = 0;
        foreach (var (a, b) in spans)
        {
            var start = a > from ? a : from;
            var end = b < to ? b : to;
            if (end > start) total += (end - start).TotalMilliseconds;
        }
        return total;
    }

    /// <summary>The time between consecutive moments, leaving out silences as long as the timeout.</summary>
    public static TimeSpan ActiveTime(IEnumerable<DateTimeOffset> moments, TimeSpan timeout)
    {
        var total = TimeSpan.Zero;
        DateTimeOffset? last = null;
        foreach (var t in moments.Order())
        {
            if (last is { } l && t - l < timeout) total += t - l;
            last = t;
        }
        return total;
    }
}

/// <summary>
/// One learning session: an exercise or a weekly review in which the learner
/// answered something (ADR-143).
/// </summary>
/// <remarks>
/// One <c>learning_session_started</c> event, and so one per exercise, kept
/// after an abandoned exercise's row is deleted. Every page that says
/// "sessions" counts these; an exercise opened and left unanswered is in
/// "exercises started" and not here.
/// </remarks>
/// <param name="Kind"><c>skill</c> or <c>review</c>.</param>
/// <param name="IsPractice">Free practice, which every learning figure leaves out.</param>
public sealed record LearningSession(
    Guid Id, Guid UserId, WordOs.Domain.Common.SkillType? Skill, string Kind, bool IsPractice, DateTimeOffset StartedAt);
