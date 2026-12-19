using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WordOs.Application.Abstractions;
using WordOs.Domain.Analytics;
using WordOs.Domain.Missions;
using WordOs.Infrastructure.Persistence;
using WordOs.Api.Endpoints;

namespace WordOs.Api.Missions;

/// <summary>
/// Makes films behind the request that asked for one (ADR-146).
/// </summary>
/// <remarks>
/// A film takes half a minute, most of it voices. Holding a phone's request
/// open that long means a learner who locks their screen loses it, so the
/// mission answers "being made" at once and the app asks again.
///
/// <para>In this process and not in a queue: the row says what is being made
/// and since when, and one left behind by a restart is picked up by the next
/// read of the mission (<see cref="WeeklyFilmOptions.StallMinutes"/>). That is
/// the same promise a queue would make, without one to run.</para>
/// </remarks>
public sealed class FilmWorkshop(
    IServiceScopeFactory scopes, IOptions<WeeklyFilmOptions> options,
    IHostApplicationLifetime lifetime, ILogger<FilmWorkshop> logger)
{
    private readonly SemaphoreSlim _benches = new(Math.Max(1, options.Value.Parallel));
    private readonly ConcurrentDictionary<Guid, Task> _making = new();

    /// <summary>Starts making this film, unless this process already is.</summary>
    public void Start(Guid filmId) =>
        _making.GetOrAdd(filmId, id => Task.Run(() => MakeAsync(id)));

    private async Task MakeAsync(Guid filmId)
    {
        var ct = lifetime.ApplicationStopping;
        try
        {
            await _benches.WaitAsync(ct);
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<FilmProducer>().ProduceAsync(filmId, ct);
            }
            finally
            {
                _benches.Release();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Shutting down. The row still says it is being made, and is
            // taken up again after the stall time.
        }
        catch (Exception e)
        {
            logger.LogError(e, "Film {FilmId} could not be made", filmId);
        }
        finally
        {
            _making.TryRemove(filmId, out _);
        }
    }
}

/// <summary>
/// One film, start to finish: a screenplay, the words found in it, the voices.
/// </summary>
/// <remarks>
/// <code>
/// the week's words ──► AI service: one text call (Groq's free tier, else Gemini)
///                        │ writes a screenplay of catalogue symbols
///                        ▼
/// every symbol checked against the catalogue, every word found in the
/// dialogue by this code and not by the model's say-so (R2)
///                        │
///                        ▼
/// each line voiced in its character's Edge voice (no key, no cost)
/// </code>
/// </remarks>
public sealed class FilmProducer(
    WordOsDbContext db, IFilmScriptWriter writer, ISpeechSynthesizer voice, DailyMissionSettingsStore store,
    IOptions<WeeklyFilmOptions> options, TimeProvider clock, ILogger<FilmProducer> logger)
{
    public async Task ProduceAsync(Guid filmId, CancellationToken ct)
    {
        var film = await db.WeeklyFilms.FirstOrDefaultAsync(f => f.Id == filmId, ct);
        if (film is not { Status: FilmStatus.Generating }) return;

        var tokens = 0;
        try
        {
            var settings = await store.GetAsync(ct);
            var o = options.Value;

            // The oldest of the week first when there are more than a story can
            // carry: they have had the longest to fade. The questions after the
            // film ask about all of them either way.
            var week = await db.Words.AsNoTracking().Where(w => film.WordIds.Contains(w.Id))
                .OrderBy(w => w.AddedAt).ToListAsync(ct);
            var words = week.DistinctBy(w => w.Text.Trim().ToLowerInvariant()).Take(settings.FilmMaxWords).ToList();
            if (words.Count == 0)
            {
                film.Fail(0);
                await db.SaveChangesAsync(ct);
                return;
            }

            var matcher = new FilmWordMatcher(words.Select(w => w.Text));
            var request = new ScriptRequest(
                words.Select(w => new ScriptWord(w.Text.Trim(), w.Meaning, w.PartOfSpeech,
                    w.DefinitionEn.Length <= 160 ? w.DefinitionEn : w.DefinitionEn[..160])).ToList(),
                film.Level.ToString(), settings.FilmTargetLines, o.MaxWordsPerLine, o.MinCoverage, o.MaxCast, o.MaxScenes,
                settings.FilmStoryQuestions, o.Places, o.Voices.Keys.ToArray(), o.Moods, o.Actions);

            (Screenplay Play, ScriptResult From)? best = null;
            for (var i = 0; i < Math.Max(1, o.Screenplays); i++)
            {
                ScriptResult result;
                try
                {
                    result = await writer.WriteAsync(request, ct);
                }
                catch (FilmUnavailableException e)
                {
                    logger.LogWarning("Film: screenplay {Attempt} failed: {Reason}", i + 1, e.Message);
                    continue;
                }
                tokens += result.Tokens;
                if (FilmScript.Normalise(result.Screenplay, o, matcher) is not { } play) continue;
                if (best is null || play.Coverage > best.Value.Play.Coverage) best = (play, result);
                if (play.Coverage >= o.MinCoverage) break;
            }

            if (best is not { } chosen)
            {
                film.Fail(tokens);
                await db.SaveChangesAsync(ct);
                return;
            }

            var (screenplay, by) = chosen;
            var audio = await VoicesAsync(screenplay, ct);
            var now = clock.GetUtcNow();
            film.Produce(
                screenplay.Title.Length > 0 ? screenplay.Title : "This week's story",
                FilmContent.ScriptJson(screenplay),
                FilmContent.QuestionsJson(screenplay.Questions),
                FilmContent.Pack(audio),
                week.Where(w => screenplay.Used.Contains(w.Text.Trim().ToLowerInvariant())).Select(w => w.Id),
                by.Model, by.PromptVersion, tokens, now);

            ServerEvents.Add(db, film.UserId, AnalyticsEventNames.WeeklyFilmGenerated, now,
                durationMs: (int)(now - film.AttemptedAt).TotalMilliseconds,
                props: new
                {
                    filmId = film.Id, words = film.WordIds.Count, used = film.UsedWordIds.Count, lines = audio.Count,
                    voiced = audio.Count(a => a.Audio is not null), tokens, model = by.Model, fallback = by.Fallback,
                },
                eventId: AnalyticsEventId.From(AnalyticsEventNames.WeeklyFilmGenerated, film.Id));
            await db.SaveChangesAsync(ct);

            await DropOldVoicesAsync(settings, now, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogError(e, "Film {FilmId} failed", filmId);
            db.ChangeTracker.Clear();
            var row = await db.WeeklyFilms.FirstOrDefaultAsync(f => f.Id == filmId, ct);
            if (row is not { Status: FilmStatus.Generating }) return;
            row.Fail(tokens);
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task<List<FilmContent.LineAudio>> VoicesAsync(Screenplay play, CancellationToken ct)
    {
        var voices = play.Cast.ToDictionary(c => c.Id, c => c.Voice);
        using var gate = new SemaphoreSlim(Math.Max(1, options.Value.VoiceParallel));

        return (await Task.WhenAll(play.Scenes.SelectMany(s => s.Lines).Select(async line =>
        {
            await gate.WaitAsync(ct);
            try
            {
                return FilmContent.AudioOf(line.Text, await voice.SynthesizeAsync(line.Text, voices[line.Speaker], ct));
            }
            catch (Exception e) when (e is SpeechUnavailableException or Infrastructure.Ai.AiCapacityException)
            {
                // The line still plays: the app shows it for as long as it
                // would take to say, without sound.
                logger.LogWarning("Film: a line has no voice: {Reason}", e.Message);
                return FilmContent.AudioOf(line.Text, null);
            }
            finally
            {
                gate.Release();
            }
        }))).ToList();
    }

    /// <summary>
    /// Drops the voices of films whose week is long over, whoever's they are.
    /// </summary>
    /// <remarks>
    /// The only thing here with a size: the screenplay stays, as the record of
    /// what was made. Done as films are made, which is as often as it needs to
    /// be, and no job has to run for it.
    /// </remarks>
    private Task<int> DropOldVoicesAsync(DailyMissionSettings settings, DateTimeOffset now, CancellationToken ct)
    {
        var before = DateOnly.FromDateTime(now.UtcDateTime).AddDays(-settings.FilmAudioRetentionDays);
        return db.WeeklyFilms.Where(f => f.CycleEnd < before && f.AudioPack != null)
            .ExecuteUpdateAsync(u => u.SetProperty(f => f.AudioPack, (byte[]?)null), ct);
    }
}
