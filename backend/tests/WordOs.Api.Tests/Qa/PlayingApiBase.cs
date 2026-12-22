using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace WordOs.Api.Tests.Qa;

/// <summary>A learner who really plays: lessons and reviews over the API, answered from the key in the database.</summary>
public abstract class PlayingApiBase(PostgresFixture db) : QaApiBase(db)
{
    /// <summary>Forward to this weekday, mid-morning in Riyadh.</summary>
    protected void GoTo(DayOfWeek day)
    {
        var offset = TimeSpan.FromHours(3);
        var now = Clock.GetUtcNow().ToOffset(offset);
        var at = new DateTimeOffset(now.Date.AddHours(10), offset);
        while (at <= now || at.DayOfWeek != day) at = at.AddDays(1);
        Clock.Advance(at - now);
    }

    protected async Task<List<Guid>> AddWordsAsync(Learner l, int count)
    {
        var ids = new List<Guid>();
        for (var i = 0; i < count; i++)
        {
            ids.Add(await AddWordAsync(l, $"w{Guid.NewGuid():N}"[..9], $"معنى {Guid.NewGuid():N}"[..14]));
            Clock.Advance(TimeSpan.FromSeconds(1));
        }
        return ids;
    }

    /// <summary>Starts an exercise, answers it and finishes it. Every skill but Speaking.</summary>
    protected async Task PlayAsync(Learner l, string skill, bool right, bool finish = true, int? only = null, TimeSpan? taking = null,
        bool practice = false)
    {
        var session = await JsonAsync(await l.Client.PostAsync($"/api/sessions/{skill}/start{(practice ? "?practice=true" : "")}", null));
        var id = session.GetProperty("id").GetGuid();
        Dictionary<Guid, string> key;
        await using (var c = Db.CreateContext())
            key = await c.SessionItems.Where(i => i.SessionId == id).ToDictionaryAsync(i => i.Id, i => i.CorrectAnswer);

        Guid? next = session.GetProperty("progress").GetProperty("nextItemId").GetGuid();
        for (var given = 0; next is { } item && given < (only ?? 200); given++)
        {
            var writing = skill == "writing";
            var reply = await l.Client.PostAsJsonAsync($"/api/sessions/{id}/{(writing ? "writing" : "answer")}", new
            {
                itemId = item,
                answer = writing ? $"Yesterday I saw {(right ? key[item] : "nothing")} near my house." : right ? key[item] : "definitely not this",
            });
            Assert.True(reply.IsSuccessStatusCode, await reply.Content.ReadAsStringAsync());
            var after = (await JsonAsync(reply)).GetProperty("progress").GetProperty("nextItemId");
            next = after.ValueKind == JsonValueKind.Null ? null : after.GetGuid();
        }
        if (taking is { } t) Clock.Advance(t);
        if (finish) (await l.Client.PostAsync($"/api/sessions/{id}/complete", null)).EnsureSuccessStatusCode();
    }

    /// <summary>Says each word once and ends the conversation.</summary>
    protected async Task SpeakAsync(Learner l)
    {
        var session = await JsonAsync(await l.Client.PostAsync("/api/sessions/speaking/start", null));
        var id = session.GetProperty("id").GetGuid();
        var words = session.GetProperty("targetWords").EnumerateArray().Select(w => w.GetProperty("text").GetString());
        var said = await l.Client.PostAsJsonAsync($"/api/sessions/{id}/speaking/turn",
            new { transcript = $"I really like {string.Join(" and ", words)} every day." });
        Assert.True(said.IsSuccessStatusCode, await said.Content.ReadAsStringAsync());
        (await l.Client.PostAsync($"/api/sessions/{id}/complete", null)).EnsureSuccessStatusCode();
    }

    /// <summary>Answers a round of the review engine to its end.</summary>
    protected async Task PlayReviewAsync(Learner l, JsonElement review, bool right = true)
    {
        var id = review.GetProperty("id").GetGuid();
        Dictionary<Guid, string> key;
        await using (var c = Db.CreateContext())
            key = await c.WeeklyReviewItems.Where(i => i.ReviewId == id).ToDictionaryAsync(i => i.Id, i => i.CorrectAnswer);

        var next = review.GetProperty("queue")[0];
        for (var guard = 0; guard < 300 && next.ValueKind != JsonValueKind.Null; guard++)
        {
            var item = next.GetProperty("id").GetGuid();
            next = (await JsonAsync(await l.Client.PostAsJsonAsync($"/api/weekly-review/{id}/answer",
                new { itemId = item, answer = right ? key[item] : "wrong" }))).GetProperty("nextItem");
        }
        (await l.Client.PostAsync($"/api/weekly-review/{id}/complete", null)).EnsureSuccessStatusCode();
    }
}
