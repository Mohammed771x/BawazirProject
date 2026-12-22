using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WordOs.Api.Endpoints;
using WordOs.Api.Progress;
using WordOs.Api.Reports;
using WordOs.Api.Tests.Qa;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Missions;
using WordOs.Domain.Review;
using WordOs.Domain.Sessions;

namespace WordOs.Api.Tests;

public class WeeklyReportRulesTests
{
    [Fact]
    public void FridayIncludesItsLastInstantInTheLearnersZone()
    {
        var india = ReportWeek.Resolve("Asia/Kolkata", null, "UTC");
        var close = DateTimeOffset.Parse("2026-12-18T18:30:00Z");
        Assert.Equal(new DateOnly(2026, 12, 11), ReportWeek.LastClosed(close.AddTicks(-1), india, DayOfWeek.Friday).End);
        var week = ReportWeek.LastClosed(close, india, DayOfWeek.Friday);
        Assert.Equal(new DateOnly(2026, 12, 12), week.Start);
        Assert.Equal(close, week.Until);
        Assert.Equal(week.End, week.Day(close.AddTicks(-1)));
        Assert.Equal(new DateOnly(2026, 12, 17), ReportWeek.LastClosed(close, india, DayOfWeek.Thursday).End);
        Assert.Equal(TimeSpan.FromMinutes(330), ReportWeek.Resolve("UTC", 330, "UTC").BaseUtcOffset);
        Assert.Equal(TimeSpan.Zero, ReportWeek.Resolve(ReportWeek.PhoneZone("UTC", 180)!, 180, "Asia/Riyadh").BaseUtcOffset);
        Assert.Equal(TimeSpan.FromHours(3), ReportWeek.Resolve("bad/zone", null, "Asia/Riyadh").BaseUtcOffset);
    }

    [Fact]
    public void WeekLengthFollowsTheLocalCalendar()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        var spring = new ReportWeek(new(2026, 3, 13), zone);
        var autumn = new ReportWeek(new(2026, 11, 6), zone);
        Assert.Equal(167, (spring.Until - spring.From).TotalHours);
        Assert.Equal(169, (autumn.Until - autumn.From).TotalHours);
    }

    [Fact]
    public void RetriesAreScoredOnceAndAnUnjudgedTurnIsNotAFailure()
    {
        var word = Guid.NewGuid();
        AnalyticsEvent Answer(int n, string? result, string name = AnalyticsEventNames.SkillAttemptSubmitted,
            SkillType skill = SkillType.Reading) =>
            AnalyticsEvent.Create(Guid.NewGuid(), name, AnalyticsSource.Server, DateTimeOffset.UnixEpoch,
                DateTimeOffset.UnixEpoch, wordId: word, skill: skill, attempt: n, result: result);
        var result = ReportSnapshot.Skill(SkillType.Reading, [Answer(1, "fail"), Answer(2, "pass")]);
        Assert.Equal(2, result.Attempts);
        Assert.Equal(0d, result.FirstAttemptAccuracy);
        Assert.Equal(.5, result.OverallAccuracy);
        Assert.Equal(.5, result.RetryRate);
        var speaking = ReportSnapshot.Skill(SkillType.Speaking, [
            Answer(1, null, skill: SkillType.Speaking),
            Answer(2, "pass", AnalyticsEventNames.SpeakingWordEvaluated, SkillType.Speaking)]);
        Assert.Equal(1, speaking.Attempts);
        Assert.Null(speaking.FirstAttemptAccuracy);
        Assert.Equal(1d, speaking.OverallAccuracy);
        Assert.Null(ReportSnapshot.Skill(SkillType.Listening, []).OverallAccuracy);
        var review = ReportSnapshot.Review([Answer(1, "fail", AnalyticsEventNames.ReviewAnswered),
            Answer(2, "pass", AnalyticsEventNames.ReviewAnswered)]);
        Assert.Equal(new ReviewResult(1, 1, 1, 0d, .5), review);
        Assert.Null(ReportSnapshot.Review([]).OverallAccuracy);
    }

    [Fact]
    public void CountsAreAbsoluteAndSmallOrZeroAccuracyBaselinesAreOmitted()
    {
        var week = new ReportWeek(new(2026, 12, 18), TimeZoneInfo.Utc);
        WeeklyFigures Figures(int days, int attempts, double first) => new(3, 4, 1, 1, 10, days, 4, 0,
            4, null, [], 0, 0, null, [new("READING", attempts, attempts, first, first, 0)], new(0, 0, 0, null, null));
        ReportSnapshot With(WeeklyFigures? previous) =>
            ReportSnapshot.Create(week, Figures(4, 10, .8), previous, 4, new StudentProgressOptions());
        Assert.Empty(With(null).Changes);
        Assert.DoesNotContain(With(Figures(0, 10, 0)).Changes, c => c.Metric == "READING");
        Assert.DoesNotContain(With(Figures(2, 9, .6)).Changes, c => c.Metric == "READING");
        var report = With(Figures(2, 10, .9));
        Assert.True(report.GoalMet);
        Assert.Equal("GOAL", report.Message);
        Assert.Contains(new Change("LEARNING_DAYS", 4, 2, "UP"), report.Changes);
        Assert.Contains(new Change("READING", 80, 90, "DOWN"), report.Changes);
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var json = JsonSerializer.Serialize(report, options);
        Assert.Equal(json, JsonSerializer.Serialize(JsonSerializer.Deserialize<ReportSnapshot>(json, options), options));
    }
}

[Collection(PostgresCollection.Name)]
public class WeeklyReportTests(PostgresFixture fixture) : QaApiBase(fixture)
{
    [SkippableFact]
    public async Task JobIsIdempotentPrivateAndFrozenAndFirstViewIsAtomic()
    {
        Skip.IfNot(Db.IsAvailable, Db.SkipReason);
        var saturday = ReportWeek.LastClosed(Clock.GetUtcNow(), TimeZoneInfo.Utc, DayOfWeek.Friday).Until.AddDays(7);
        // Registered before the clock moves: a token dated ahead of the real time is refused.
        var learner = await RegisterAsync();
        var other = await RegisterAsync();
        Clock.Advance(saturday.AddHours(9) - Clock.GetUtcNow());
        var word = await AddWordAsync(learner, "river", "نهر");
        var at = Clock.GetUtcNow();
        await using (var db = Db.CreateContext())
        {
            var user = await db.Users.SingleAsync(u => u.Id == learner.Id);
            user.AdvanceOnboarding(OnboardingStage.Complete);
            user.ChooseWeeklyGoal(1);
            var session = SkillSession.Start(user.Id, SkillType.Reading, CefrLevel.B1, at);
            session.Complete(at.AddSeconds(20));
            db.SkillSessions.Add(session);
            ServerEvents.Attempt(db, session, "q", word, 1, 1, false, 100, at);
            ServerEvents.Attempt(db, session, "q", word, 2, 2, true, 100, at.AddSeconds(1));
            var review = WeeklyReview.Start(user.Id, at.AddDays(-7), at.AddMinutes(1));
            var practice = WeeklyReview.StartPractice(user.Id, review, at.AddMinutes(2));
            foreach (var round in new[] { review, practice })
            {
                var item = round.AddItem(WeeklyReviewItem.Create(word, "river", ["نهر", "بحر"], "نهر"));
                ServerEvents.LearningStarted(db, user.Id, round.Id, null, "review", round.IsPractice, round.StartedAt);
                round.RecordAttempt(item, round.IsPractice, 3);
                ServerEvents.Add(db, user.Id, AnalyticsEventNames.ReviewAnswered, round.StartedAt,
                    sessionId: round.Id, wordId: word, attempt: 1, passed: round.IsPractice);
                if (!round.IsPractice)
                {
                    round.RecordAttempt(item, true, 3);
                    ServerEvents.Add(db, user.Id, AnalyticsEventNames.ReviewAnswered, round.StartedAt.AddSeconds(3),
                        sessionId: round.Id, wordId: word, attempt: 2, passed: true);
                }
                round.Complete(round.StartedAt.AddSeconds(5));
                db.WeeklyReviews.Add(round);
            }
            var mission = DailyMission.Create(user.Id, DateOnly.FromDateTime(at.UtcDateTime), 0,
                MissionType.CoreSkillDuties, at);
            mission.Add(MissionItemType.SkillDuty, word, at, SkillType.Reading).Complete(at);
            mission.Recount(at);
            db.DailyMissions.Add(mission);
            await db.SaveChangesAsync();
        }
        (await learner.Client.GetAsync("/api/hub?timeZone=Etc%2FUTC")).EnsureSuccessStatusCode();
        var until = ReportWeek.LastClosed(at, TimeZoneInfo.Utc, DayOfWeek.Friday).Until.AddDays(7);
        Clock.Advance(until - at);
        async Task Sweep()
        {
            await using var scope = Factory!.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<WeeklyReportService>().GenerateDueAsync(default);
        }
        await Task.WhenAll(Sweep(), Sweep());
        await using var context = Db.CreateContext();
        var row = await context.WeeklyReports.AsNoTracking().SingleAsync(r => r.UserId == learner.Id);
        Assert.Equal(1, row.TotalWordsAdded);
        Assert.Equal(1, row.LearningDays);
        Assert.Equal(2, row.LearningSessions);
        Assert.Equal(25000L, row.LearningDuration);
        Assert.True(row.GoalMet);
        Assert.Equal(1d, row.DailyMissionCompletionRate);
        Assert.Equal(.5, row.WeeklyReviewAccuracy);
        Assert.Null(row.FilmCompletionStatus);
        var hub = await JsonAsync(await learner.Client.GetAsync("/api/hub"));
        Assert.Equal(row.Id, hub.GetProperty("unreadWeeklyReportId").GetGuid());
        var route = $"/api/weekly-reports/{row.Id}";
        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.GetAsync(route)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.PostAsync(route + "/view", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.Client.GetAsync("/api/admin/weekly-reports")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await NewClient().GetAsync("/api/weekly-reports")).StatusCode);
        var snapshot = (await JsonAsync(await learner.Client.GetAsync(route))).GetProperty("snapshot");
        Assert.Equal(.5, snapshot.GetProperty("stats").GetProperty("skills")[0].GetProperty("overallAccuracy").GetDouble());
        var stats = snapshot.GetProperty("stats");
        Assert.Equal(1, stats.GetProperty("practiced").GetInt32());
        Assert.Equal(1, stats.GetProperty("practice").GetInt32());
        Assert.Equal(0, stats.GetProperty("review").GetProperty("firstAttemptAccuracy").GetDouble());
        Assert.Equal(1, stats.GetProperty("review").GetProperty("correct").GetInt32());
        Assert.Null((await context.WeeklyReports.AsNoTracking().SingleAsync(r => r.Id == row.Id)).ViewedAt);
        await AddWordAsync(learner, "bank", "ضفة");
        await Sweep();
        var later = (await JsonAsync(await learner.Client.GetAsync(route))).GetProperty("snapshot");
        Assert.Equal(snapshot.GetRawText(), later.GetRawText());
        var first = Clock.GetUtcNow();
        (await learner.Client.PostAsync(route + "/view", null)).EnsureSuccessStatusCode();
        Clock.SkipDays(1);
        (await learner.Client.PostAsync(route + "/view", null)).EnsureSuccessStatusCode();
        Assert.Equal(first, (await context.WeeklyReports.AsNoTracking().SingleAsync(r => r.Id == row.Id)).ViewedAt);
        Clock.SkipDays(14);
        await Sweep();
        var history = (await JsonAsync(await learner.Client.GetAsync("/api/weekly-reports"))).GetProperty("reports");
        Assert.Equal(3, history.GetArrayLength());
        Assert.Equal(row.Id, history[2].GetProperty("id").GetGuid());
    }
}
