using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WordOs.Api.Admin;
using WordOs.Application.Abstractions;
using WordOs.Application.Lexicon;
using WordOs.Application.Words;
using WordOs.Domain.Analytics;
using WordOs.Domain.Common;
using WordOs.Domain.Lexicon;
using WordOs.Domain.Users;
using WordOs.Domain.Words;
using WordOs.Infrastructure.Ai;
using WordOs.Infrastructure.Persistence;

namespace WordOs.Api.Endpoints;

public static class WordEndpoints
{
    public sealed record WordCandidateResponse(
        string SenseId,
        string Text,
        string Meaning,
        string DefinitionEn,
        string PartOfSpeech,
        string? SuggestedLevel,
        bool IsSpellingSuggestion,
        // True when the asking learner already owns this sense (ADR-136), so
        // the search shows "added" instead of offering an add that the server
        // would refuse with WORD_ALREADY_ADDED. Set only by /lookup; every
        // other place that shapes a candidate leaves it false.
        bool AlreadyAdded = false);

    // `[property: ...]` — see the note in AuthEndpoints: without it the
    // annotations bind to the constructor parameter and never run.
    /// <param name="SenseId">
    /// The lexicon sense being added — the ordinary path, and the only one that
    /// results in a <see cref="MeaningSource.Lexicon"/> meaning. Optional now
    /// only because the other two paths identify the word by its text instead
    /// (ADR-072, ADR-073); one of the three must still say which word.
    /// </param>
    /// <param name="CustomMeaning">
    /// The Arabic meaning the learner typed for themselves (ADR-072). The word
    /// need not be one the lexicon holds (ADR-075) — but it must still be a
    /// word: the checker is asked, and a string it does not recognise as
    /// English is refused with the spelling it thinks was meant.
    /// </param>
    /// <param name="FromSessionId">
    /// Add the word with the meaning it carries <i>in this session's passage</i>
    /// (ADR-073). The meaning is read from the glossary this server stored when
    /// it generated the passage, never from the request: what the client sends
    /// is which session and which word, and the server answers what that word
    /// meant there.
    /// </param>
    public sealed record AddWordRequest(
        [property: MaxLength(64)] string? SenseId,
        [property: MaxLength(128)] string? Text,
        [property: MaxLength(256)] string? Meaning,
        [property: MaxLength(256)] string? CustomMeaning = null,
        Guid? FromSessionId = null);
    // No "accept anyway" (ADR-112). A meaning the checker rejects is never
    // stored: every skill marks answers against it, so a wrong one is five
    // sessions teaching the wrong thing. An older app still sending
    // `acceptAnyway` is refused like any other — the field is simply ignored.

    /// <summary>
    /// One row of a stored passage glossary, as <c>SessionEndpoints</c> wrote it.
    /// </summary>
    /// <remarks>
    /// Declared again rather than shared: this is a persisted JSON shape, and
    /// two endpoints reading the same stored bytes is exactly the case where a
    /// shared record turns a display tweak in one into a silent parse change in
    /// the other.
    /// </remarks>
    private sealed record StoredGlossaryRow(
        string? Word,
        string? Meaning,
        string? PartOfSpeech);

    private static readonly JsonSerializerOptions GlossaryJsonOptions =
        new() { PropertyNameCaseInsensitive = true };

    /// <summary>The lexicon facts a word needs, however its meaning was chosen.</summary>
    private sealed record LexiconFacts(
        string SenseId,
        string Text,
        string MeaningAr,
        string DefinitionEn,
        string PartOfSpeech,
        CefrLevel? CefrLevel);

    /// <param name="Form">
    /// Which form of the word this entry is — <c>past</c>, <c>pastParticiple</c>,
    /// <c>ing</c>, <c>plural</c> — or null when it is the word itself
    /// (ADR-056).
    ///
    /// <para>Sent as a stable key, not a sentence: the client says it in the
    /// learner's language (ADR-035). Derived from the sense id the entry was
    /// built from rather than stored twice (ADR-045).</para>
    /// </param>
    public sealed record WordResponse(
        Guid Id,
        string SenseId,
        string Text,
        string Meaning,
        string DefinitionEn,
        string PartOfSpeech,
        string? Form,
        string CefrLevel,
        string State,
        string? CurrentSkill,
        DateTimeOffset AddedAt,
        DateTimeOffset? NextEligibleAt,
        int ExposureCount,
        // The five per-skill rows. The client draws the pipeline from these
        // rather than inferring it from `currentSkill` — which is exactly the
        // difference between rendering server state and recomputing it (R1).
        IReadOnlyList<WordSkillResponse> Skills);

    public sealed record WordSkillResponse(
        string Skill,
        string Status,
        DateTimeOffset? AvailableAt,
        int Attempts,
        DateTimeOffset? PassedAt);

    /// <param name="Meaning">The Arabic wording the learner now wants.</param>
    /// <param name="ReplaceWithSenseId">
    /// Set only after the learner has been told the meaning belongs to a
    /// <i>different</i> English word and has chosen to swap: this word is
    /// removed and that sense is added in its place, starting from the
    /// beginning of the pipeline (ADR-101).
    /// </param>
    public sealed record ChangeMeaningRequest(
        [property: Required, MaxLength(256)] string Meaning,
        [property: MaxLength(64)] string? ReplaceWithSenseId = null);

    public sealed record WordEventResponse(
        string Type,
        string? Skill,
        DateTimeOffset CreatedAt);

    public static IEndpointRouteBuilder MapWordEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/words")
            .WithTags("Words")
            .RequireAuthorization();

        group.MapGet("/lookup", LookupAsync)
            .RequireRateLimiting(RateLimitPolicies.Lookup);

        group.MapGet("/define", DefineAsync)
            .RequireRateLimiting(RateLimitPolicies.Lookup);

        group.MapPost("", AddAsync);
        group.MapGet("", ListAsync);
        group.MapGet("/{id:guid}", DetailAsync);
        group.MapDelete("/{id:guid}", DeleteAsync);
        group.MapPatch("/{id:guid}/meaning", ChangeMeaningAsync);

        return app;
    }

    /// <summary>
    /// Search over the lexicon, in either language.
    /// </summary>
    /// <remarks>
    /// Typing <c>bo</c> returns every sense whose word starts with those
    /// letters, each carrying the word, its CEFR level and the Arabic meaning
    /// of <i>that sense</i>.
    ///
    /// Three things make it answer more than a plain prefix does:
    ///
    /// * <b>Arabic in, English out.</b> A query written in Arabic searches the
    ///   meanings instead of the spellings, so <c>يذهب</c> finds <c>go</c>
    ///   (ADR-034). Both sides are folded to one unvocalised form first,
    ///   because the glosses carry diacritics and nobody types them.
    /// * <b>Inflections.</b> When nothing starts with what was typed, the
    ///   surface form is resolved the way the reading screen resolves a tapped
    ///   word, so <c>went</c> finds <c>go</c> rather than nothing at all.
    /// * <b>One-letter words.</b> <c>a</c> and <c>I</c> are words; they are
    ///   matched exactly rather than as a prefix, which is what keeps a single
    ///   letter from returning a page of the dictionary.
    ///
    /// The result set is bounded and the query length is capped, so the
    /// endpoint cannot be walked to dump the lexicon (docs/07-SECURITY.md §6).
    /// </remarks>
    private static async Task<IResult> LookupAsync(
        string? q,
        ClaimsPrincipal principal,
        WordOsDbContext db,
        CancellationToken ct)
    {
        // Control characters are stripped rather than searched for: PostgreSQL
        // refuses a NUL byte in a text value, and a pasted one is a crash, not
        // a query.
        var raw = SearchTerm.Clean(q);

        if (raw.Length == 0) return Results.Ok(Array.Empty<WordCandidateResponse>());
        if (raw.Length > 64)
            return Problems.BadRequest("QUERY_TOO_LONG", "Search term is too long.");

        var candidates = await SearchLexiconAsync(raw, db, ct);

        return Results.Ok(
            await MarkOwnedAsync(candidates, principal.UserId(), db, ct));
    }

    /// <summary>
    /// Flags the candidates the learner already has (ADR-136).
    /// </summary>
    /// <remarks>
    /// The same identity the add path refuses a duplicate on: the sense, or —
    /// for a word added with a meaning the learner wrote — the same text with
    /// the same meaning. One query for the whole page, bounded by the 25 rows
    /// the search returns. Deleted words are out of it through the query
    /// filter, so a word the learner removed is offered again (ADR-071).
    /// </remarks>
    private static async Task<List<WordCandidateResponse>> MarkOwnedAsync(
        List<WordCandidateResponse> candidates,
        Guid? userId,
        WordOsDbContext db,
        CancellationToken ct)
    {
        if (userId is null || candidates.Count == 0) return candidates;

        var senseIds = candidates.Select(c => c.SenseId).Distinct().ToList();
        var texts = candidates
            .Select(c => c.Text.ToLowerInvariant()).Distinct().ToList();

        var owned = await db.Words
            .Where(w => w.UserId == userId
                        && (senseIds.Contains(w.SenseId)
                            || texts.Contains(w.Text.ToLower())))
            .Select(w => new { w.SenseId, w.Text, w.Meaning })
            .ToListAsync(ct);

        if (owned.Count == 0) return candidates;

        return candidates
            .Select(c => owned.Any(o =>
                    o.SenseId == c.SenseId
                    || (string.Equals(o.Text, c.Text,
                            StringComparison.OrdinalIgnoreCase)
                        && o.Meaning == c.Meaning))
                ? c with { AlreadyAdded = true }
                : c)
            .ToList();
    }

    /// <summary>The lexicon's answer to a cleaned, length-checked term.</summary>
    private static async Task<List<WordCandidateResponse>> SearchLexiconAsync(
        string raw,
        WordOsDbContext db,
        CancellationToken ct)
    {
        if (ArabicText.ContainsArabic(raw))
            return await SearchByMeaningAsync(raw, db, ct);

        var query = raw.ToLowerInvariant();

        // A single letter is a word, not a prefix: "a" and "I" must be
        // addable, and matching them as prefixes would return the dictionary.
        if (query.Length == 1)
        {
            return await ProjectAsync(
                db.ActiveLexicon.Where(l => l.TextNormalized == query), 25, ct);
        }

        var matches = await ProjectAsync(
            db.ActiveLexicon.Where(l => l.TextNormalized.StartsWith(query)),
            25, ct, exactly: query);

        if (matches.Count > 0) return matches;

        // Nothing starts with it. The learner may simply have typed the word as
        // they met it — "went", "studies", "running" — so the base forms are
        // tried before giving up. The exact spelling was already tried above.
        foreach (var candidate in SurfaceForms.CandidatesFor(query).Skip(1))
        {
            var resolved = await ProjectAsync(
                db.ActiveLexicon.Where(l => l.TextNormalized == candidate), 25, ct);

            if (resolved.Count > 0) return resolved;
        }

        return [];
    }

    /// <summary>
    /// The English words whose Arabic meaning matches what was typed.
    /// </summary>
    /// <remarks>
    /// Ordered by how close the match is before how common the word is: a gloss
    /// that <i>is</i> the query outranks one that merely contains it, so
    /// <c>ذهب</c> offers the verb before "18-karat gold".
    /// </remarks>
    private static async Task<List<WordCandidateResponse>> SearchByMeaningAsync(
        string raw,
        WordOsDbContext db,
        CancellationToken ct)
    {
        var term = ArabicText.Normalize(raw);
        if (term.Length < 2) return [];

        // EF parameterises both; the term never becomes SQL text. The wildcards
        // are escaped so a learner typing % or _ searches for those characters.
        var contains = $"%{term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";

        return await db.ActiveLexicon
            .Where(l => EF.Functions.Like(l.MeaningArNormalized, contains, "\\"))
            .OrderBy(l => l.MeaningArNormalized == term ? 0
                : l.MeaningArNormalized.StartsWith(term) ? 1 : 2)
            .ThenBy(l => l.FrequencyRank)
            .ThenBy(l => l.TextNormalized)
            .ThenBy(l => l.SenseId)
            .Take(25)
            .Select(l => new WordCandidateResponse(
                l.SenseId, l.Text, l.MeaningAr, l.DefinitionEn, l.PartOfSpeech,
                l.CefrLevel != null ? l.CefrLevel.Value.ToWire() : null,
                false))
            .ToListAsync(ct);
    }

    /// <summary>The wire shape, ordered the way autocomplete wants it.</summary>
    /// <param name="exactly">
    /// What the learner typed, when this is a prefix search.
    /// </param>
    /// <remarks>
    /// The word somebody typed comes before anything that merely starts with
    /// it, whatever the ranking says. Without this, typing <c>go</c> answered
    /// <c>goodbye</c>: the authored closed-class words carry a rank of -1 so
    /// that <c>is</c> and <c>the</c> are findable, and -1 beats every measured
    /// frequency there is.
    /// </remarks>
    private static Task<List<WordCandidateResponse>> ProjectAsync(
        IQueryable<LexiconEntry> query,
        int take,
        CancellationToken ct,
        string? exactly = null) =>
        query
            .OrderBy(l => exactly != null && l.TextNormalized == exactly ? 0 : 1)
            .ThenBy(l => l.FrequencyRank)
            .ThenBy(l => l.TextNormalized)
            .ThenBy(l => l.SenseId)
            .Take(take)
            .Select(l => new WordCandidateResponse(
                l.SenseId, l.Text, l.MeaningAr, l.DefinitionEn, l.PartOfSpeech,
                l.CefrLevel != null ? l.CefrLevel.Value.ToWire() : null,
                false))
            .ToListAsync(ct);

    /// <summary>
    /// Exact lookup of a word as it appears in a passage.
    /// </summary>
    /// <remarks>
    /// The reading screen lets a learner tap any word to see what it means
    /// (Part 2 §17). That word arrives inflected — <c>researching</c>,
    /// <c>studies</c> — so the spelling is resolved here, against the lexicon,
    /// rather than guessed at on the device (rule R1).
    ///
    /// <c>matchedText</c> tells the client which spelling actually answered, so
    /// the sheet can say "researching → research" instead of silently showing a
    /// different word's definition.
    ///
    /// Senses come back for the resolved word only: this is a definition, not a
    /// search, and it must not become a second way to walk the lexicon.
    /// </remarks>
    private static async Task<IResult> DefineAsync(
        string? w,
        WordOsDbContext db,
        CancellationToken ct)
    {
        var word = SearchTerm.Clean(w);
        if (word.Length is 0 or > 64)
            return Problems.BadRequest("BAD_WORD", "Provide a single word.");

        foreach (var candidate in SurfaceForms.CandidatesFor(word))
        {
            var senses = await db.ActiveLexicon
                .Where(l => l.TextNormalized == candidate)
                .OrderBy(l => l.FrequencyRank)
                .ThenBy(l => l.SenseId)
                .Take(6)
                .Select(l => new WordCandidateResponse(
                    l.SenseId, l.Text, l.MeaningAr, l.DefinitionEn,
                    l.PartOfSpeech,
                    l.CefrLevel != null ? l.CefrLevel.Value.ToWire() : null,
                    false))
                .ToListAsync(ct);

            if (senses.Count > 0)
            {
                return Results.Ok(new
                {
                    query = word,
                    matchedText = senses[0].Text,
                    senses,
                });
            }
        }

        // A name, a number, or a word the lexicon does not carry. Answering
        // 200-with-nothing rather than 404 keeps this a normal outcome for the
        // client: the word can still be pronounced, it just has no entry.
        return Results.Ok(new
        {
            query = word,
            matchedText = (string?)null,
            senses = Array.Empty<WordCandidateResponse>(),
        });
    }

    /// <summary>
    /// Adds a word to the learner's pipeline.
    /// </summary>
    /// <remarks>
    /// Three ways in, and they differ only in <b>where the Arabic meaning comes
    /// from</b>. The word itself is resolved against the lexicon every time: the
    /// meaning is what the learner may choose, not the spelling, because a CEFR
    /// level, a part of speech and a definition are needed to generate content
    /// about it and nothing can supply those for a string nobody recognises.
    ///
    /// <list type="number">
    /// <item><b>A lexicon sense</b> (<c>senseId</c>) — the original path,
    /// unchanged. The body is a <i>lookup key</i>: the sense is re-resolved and
    /// the stored row is copied, so a forged level, definition or meaning is
    /// discarded (ADR-012, docs/07-SECURITY.md §5).</item>
    ///
    /// <item><b>A meaning the learner typed</b> (<c>customMeaning</c>) — ADR-072.
    /// The one thing the client may genuinely author, and it is theirs to
    /// author: the Arabic glosses are a machine join of three datasets and
    /// <c>sell</c> offers "أَقْنَعَ بِـ" before "باع". A learner who knows what they
    /// meant should not have to accept the join's guess.</item>
    ///
    /// <item><b>The meaning from a passage</b> (<c>fromSessionId</c>) — ADR-073.
    /// The client says which session and which word; the meaning is read from
    /// the glossary <i>this server stored</i> when it generated the passage.
    /// Nothing about the meaning is taken from the request, which is the point:
    /// the client used to fetch the senses and pick the closest one itself, and
    /// picked wrong often enough that words were filed under meanings the
    /// learner had never seen.</item>
    /// </list>
    /// </remarks>
    private static async Task<IResult> AddAsync(
        AddWordRequest request,
        ClaimsPrincipal principal,
        WordOsDbContext db,
        WordOsConfiguration config,
        IAiContentService ai,
        AttemptLimiter attempts,
        HttpContext http,
        TimeProvider clock,
        CancellationToken ct)
    {
        if (!MiniValidator.TryValidate(request, out var errors))
            return Results.ValidationProblem(errors);

        var userId = principal.UserId();
        if (userId is null) return Results.Unauthorized();

        var text = SearchTerm.Clean(request.Text);
        var custom = SearchTerm.Clean(request.CustomMeaning);

        string senseId;
        string storedText;
        string storedMeaning;
        string definitionEn;
        string partOfSpeech;
        CefrLevel? level;
        MeaningSource source;
        MeaningCheckResult? check = null;

        if (request.FromSessionId is { } sessionId)
        {
            // ── The word as this passage used it (ADR-073) ──────────────────
            if (text.Length == 0)
                return Problems.BadRequest("BAD_WORD", "Provide a word.");

            // Scoped to the caller: another learner's session is not
            // addressable, and answers 404 rather than 403 so the id itself
            // reveals nothing (docs/07-SECURITY.md §4).
            var session = await db.SkillSessions.FirstOrDefaultAsync(
                s => s.Id == sessionId && s.UserId == userId, ct);

            if (session?.GlossaryJson is null)
            {
                return Problems.NotFound(
                    "SESSION_NOT_FOUND", "That passage is no longer available.");
            }

            // Case-insensitive, and every field treated as nullable despite the
            // record saying otherwise. This JSON was written by an older build
            // of this service and sits in the database until the session ages
            // out; `Deserialize` will happily hand back a row of nulls for a
            // shape it does not recognise, and the `.Trim()` below would then be
            // a 500 rather than a miss.
            var glossary =
                JsonSerializer.Deserialize<List<StoredGlossaryRow>>(
                    session.GlossaryJson, GlossaryJsonOptions) ?? [];

            var row = glossary.FirstOrDefault(g =>
                string.Equals(g.Word?.Trim(), text, StringComparison.OrdinalIgnoreCase));

            // The generator glosses every content word, but not every word: a
            // name or a number has no entry. Refusing here is what sends the
            // client back to the ordinary dictionary sheet, which is the right
            // answer for a word this passage never explained.
            if (row is null || string.IsNullOrWhiteSpace(row.Meaning))
            {
                return Problems.NotFound(
                    "NOT_IN_PASSAGE",
                    "This passage has no meaning recorded for that word.");
            }

            var facts = await ResolveLexiconAsync(text, db, ct);
            if (facts is null) return LexiconMiss(text);

            storedText = facts.Text;
            storedMeaning = row.Meaning!.Trim();

            // The passage's meaning is the AI's, so its description is too
            // (ADR-130). `facts` is the lexicon's *commonest* sense, and its
            // definition stored `hidden = مخفي` beside "past participle of
            // hide" and `keep = نحتفظ` beside "stick to correctly" — the
            // `habit` fault of ADR-105, on the passage path.
            //
            // One call, made here rather than by asking every generated
            // passage to define every word it glosses: a learner adds a few
            // words from a passage, and the passage glosses dozens.
            var passageSenses = await SensesOfAsync(facts.Text, db, ct);

            WordDescription DescribePassage(MeaningCheck v)
            {
                var sense = SenseForLearnerMeaning(storedMeaning, passageSenses, v);
                return new WordDescription(
                    CheckersDefinition(v) ?? sense?.DefinitionEn ?? string.Empty,
                    // From the same answer as the definition, so the two
                    // agree: the glossary gave `waiting` the role "verb" in
                    // its sentence and the Arabic انتظار, a noun. The glossary
                    // is next — it still knows the word's role in its
                    // sentence ("will" is an auxiliary there, a noun three
                    // entries up) — then the lexicon.
                    CheckersPartOfSpeech(v) is { Length: > 0 } said
                        ? said
                        : !string.IsNullOrWhiteSpace(row.PartOfSpeech)
                            ? row.PartOfSpeech.Trim()
                            : facts.PartOfSpeech,
                    CheckersLevel(v) ?? facts.CefrLevel);
            }

            if (attempts.CheckMeaning(userId.Value, http.Response) is { } limited) return limited;

            MeaningCheck described;
            try
            {
                described = await CheckUntilFinalAsync(
                    ai,
                    new MeaningCheckRequest(
                        facts.Text,
                        Describe(passageSenses),
                        facts.PartOfSpeech,
                        storedMeaning,
                        LearnerLanguage.From(http.Request),
                        KnownWord: true),
                    config.MeaningCheckAttempts,
                    v => v.Matches && DescribePassage(v).IsComplete,
                    ct);
            }
            catch (Exception e) when (e is AiServiceException
                                          or HttpRequestException
                                          or TaskCanceledException)
            {
                // Whole or not at all (ADR-131): "not now", and nothing stored.
                return MeaningCheckUnavailable();
            }

            // Disputed out of its sentence (`making = اتخاذ`, which is right in
            // "making a decision"), or never described completely. The word is
            // not added half-built; the learner is sent to the dictionary sheet
            // — where they pick a sense or write their own meaning, each
            // complete — which is what the client already does for a word the
            // passage never glossed. Same code, so no app needs updating.
            var passageDescription = DescribePassage(described);
            if (!described.Matches || !passageDescription.IsComplete)
            {
                return Problems.NotFound(
                    "NOT_IN_PASSAGE",
                    "This passage's meaning for that word could not be described.");
            }

            definitionEn = passageDescription.DefinitionEn;
            partOfSpeech = passageDescription.PartOfSpeech;
            level = passageDescription.Level;
            source = MeaningSource.Passage;
            senseId = CustomSenses.For(storedText, storedMeaning);
        }
        else if (custom.Length > 0)
        {
            // ── A meaning the learner wrote (ADR-072) ───────────────────────
            if (text.Length == 0)
                return Problems.BadRequest("BAD_WORD", "Provide a word.");

            if (!ArabicText.ContainsArabic(custom))
            {
                // The whole pipeline asks "what does this mean?" and marks the
                // answer against this string. A meaning written in English
                // would make every Reading and Listening question unanswerable
                // by its own key, so it is refused here rather than discovered
                // two days later in a session.
                return Problems.BadRequest(
                    "MEANING_NOT_ARABIC",
                    "Write the meaning in Arabic.");
            }

            // Null is no longer a refusal (ADR-075). The lexicon is a machine
            // join of WordNet and a CEFR list and it has holes — and a word it
            // has never heard of is precisely the word a learner is most likely
            // to want to write their own meaning for. What the lexicon used to
            // settle — is this an English word, what kind of word, how hard —
            // the checker is asked instead.
            var facts = await ResolveLexiconAsync(text, db, ct);

            // Kept as rows, not only as the strings the checker reads: the
            // checker answers with a *number* into this list, and the row it
            // names is where the stored definition comes from (ADR-105).
            var senses = facts is null
                ? new List<SenseRow>()
                : await SensesOfAsync(facts.Text, db, ct);

            // The one place in this service where a model is asked about
            // something the learner typed *before* it is stored (ADR-074).
            // Everything downstream marks answers against this string, so a
            // meaning that is wrong or misspelled is not a cosmetic problem —
            // it is five sessions asking the wrong question.
            // Everything a written meaning is stored with (ADR-129): the
            // checker's description of it, the lexicon filling only gaps.
            WordDescription DescribeWritten(MeaningCheck v)
            {
                var sense = SenseForLearnerMeaning(custom, senses, v);
                return new WordDescription(
                    CheckersDefinition(v) ?? sense?.DefinitionEn ?? string.Empty,
                    CheckersPartOfSpeech(v) is { Length: > 0 } said
                        ? said
                        : sense?.PartOfSpeech ?? facts?.PartOfSpeech ?? string.Empty,
                    CheckersLevel(v) ?? facts?.CefrLevel);
            }

            // An answer worth acting on: a refusal of either kind, a
            // correction, or an acceptance with everything the word needs.
            bool IsFinal(MeaningCheck v) =>
                !v.Matches
                || (facts is null && !v.WordRecognized)
                || (v.Corrected is { Length: > 0 } c
                    && !string.Equals(c, custom, StringComparison.Ordinal))
                || DescribeWritten(v).IsComplete;

            if (attempts.CheckMeaning(userId.Value, http.Response) is { } limited) return limited;

            MeaningCheck verdict;
            try
            {
                verdict = await CheckUntilFinalAsync(
                    ai,
                    new MeaningCheckRequest(
                        facts?.Text ?? text,
                        // Nothing to judge against for an unknown word, and
                        // that is the signal: the checker answers from its own
                        // knowledge instead of from a list this service does
                        // not have.
                        Describe(senses),
                        facts?.PartOfSpeech ?? string.Empty,
                        custom,
                        LearnerLanguage.From(http.Request),
                        KnownWord: facts is not null),
                    config.MeaningCheckAttempts,
                    IsFinal,
                    ct);
            }
            catch (Exception e) when (e is AiServiceException
                                          or HttpRequestException
                                          or TaskCanceledException)
            {
                // No fallback exists for this question, so the honest answer is
                // "not now" — the learner's session is untouched and the word
                // is unsaved (ADR-074). 503 rather than 500: it clears.
                return Problems.Unavailable(
                    "MEANING_CHECK_UNAVAILABLE",
                    "Could not check that meaning just now. Try again in a moment.");
            }

            // Asked first, and not overridable (ADR-075). "What does this mean"
            // is a question about a word, so there is nothing to ask about a
            // string that is not one — and unlike a contested meaning, nobody
            // is served by `asdfgh` entering a pipeline that will spend five
            // sessions on it. The learner is told the spelling we think they
            // meant and can add that instead, which is a smaller, better ask
            // than "are you sure?".
            if (facts is null && !verdict.WordRecognized)
            {
                return Results.Json(
                    new
                    {
                        error = new
                        {
                            code = "WORD_NOT_RECOGNIZED",
                            message = verdict.Note,
                            correctedWord = verdict.CorrectedWord,
                        },
                    },
                    statusCode: StatusCodes.Status409Conflict);
            }

            if (!verdict.Matches)
            {
                // Final (ADR-112). The learner is shown what the checker said
                // and the meanings it would accept, and saves one of those —
                // or a wording of their own the checker agrees with.
                return Results.Json(
                    new
                    {
                        error = new
                        {
                            code = "MEANING_REJECTED",
                            message = verdict.Note,
                            suggestions = verdict.Suggestions,
                            corrected = verdict.Corrected,
                        },
                    },
                    statusCode: StatusCodes.Status409Conflict);
            }

            // A meaning the checker accepted but would spell differently is the
            // same refusal with one suggestion: silently storing the correction
            // would put words in the learner's mouth, and silently storing the
            // misspelling would teach it.
            if (verdict.Matches
                && verdict.Corrected is { Length: > 0 } corrected
                && !string.Equals(corrected, custom, StringComparison.Ordinal))
            {
                return Results.Json(
                    new
                    {
                        error = new
                        {
                            code = "MEANING_REJECTED",
                            message = verdict.Note,
                            suggestions = new[] { corrected },
                            corrected,
                        },
                    },
                    statusCode: StatusCodes.Status409Conflict);
            }

            storedText = facts?.Text ?? text;
            storedMeaning = custom;
            // A meaning the learner wrote is described by the checker that
            // read it — part of speech, definition and band — and the lexicon
            // only fills what the checker left out (ADR-129, the product
            // owner's rule: "picked from the dictionary, the dictionary's;
            // written by the learner, the AI's").
            //
            // The lexicon describes *its* senses, and a learner who writes
            // their own meaning has often written one it lacks: it holds
            // `associated` only as the past forms of `associate`, so
            // `associated = مرتبط` was stored as a verb and taught as one.
            // Before that, the commonest sense's definition stored `habit =
            // عادة` beside a monk's robe (ADR-105).
            //
            // Filtered, because the model reports and this decides (rule R2):
            // a part of speech this app cannot label and a band outside the
            // ladder are dropped, and the fallback applies.
            // Whole or not at all (ADR-131): a word stored without a
            // definition, a part of speech or a band is half a word, and every
            // skill downstream is built from all three. Asked again already;
            // still incomplete, it is "not now", exactly as an outage is, and
            // nothing is stored.
            var description = DescribeWritten(verdict);
            if (!description.IsComplete) return MeaningCheckUnavailable();

            definitionEn = description.DefinitionEn;
            partOfSpeech = description.PartOfSpeech;
            level = description.Level;
            source = MeaningSource.Learner;
            // Only an approved meaning reaches this line (ADR-112).
            check = MeaningCheckResult.Approved;
            senseId = CustomSenses.For(storedText, storedMeaning);
        }
        else
        {
            // ── A lexicon sense: unchanged (ADR-012) ────────────────────────
            if (string.IsNullOrWhiteSpace(request.SenseId))
            {
                return Problems.BadRequest(
                    "BAD_REQUEST",
                    "Choose a meaning or write one.");
            }

            // A client must not be able to mint a `custom:` id and post it as
            // though the lexicon had issued it — that is the one way a forged
            // meaning could reach the database through this path.
            if (CustomSenses.IsCustom(request.SenseId))
            {
                return Problems.BadRequest(
                    "BAD_SENSE", "That is not a dictionary meaning.");
            }

            // `LexiconEntries`, not `ActiveLexicon`: resolution, not discovery
            // (ADR-096). A sense id is exact and namespaced per edition, so
            // filtering adds nothing — and a learner who opened the add sheet
            // before the setting moved would otherwise be told their word no
            // longer exists.
            var entry = await db.LexiconEntries
                .FirstOrDefaultAsync(l => l.SenseId == request.SenseId, ct);

            if (entry is null)
            {
                return Problems.NotFound(
                    "WORD_NOT_FOUND",
                    "That word and meaning are not in the dictionary.");
            }

            senseId = entry.SenseId;
            storedText = entry.Text;
            storedMeaning = entry.MeaningAr;
            definitionEn = entry.DefinitionEn;
            partOfSpeech = entry.PartOfSpeech;
            level = entry.CefrLevel;
            source = MeaningSource.Lexicon;
        }

        // Different sources can produce identical cards with distinct sense
        // ids. Serialize the check and write for this learner, after any AI call.
        await using var serialised = await RowLock.AcquireAsync(db, "vocabulary", userId.Value, ct);
        if (await OwnsMeaningAsync(db, userId.Value, senseId, storedText, storedMeaning, ct))
        {
            return Problems.Conflict(
                "WORD_ALREADY_ADDED",
                "You have already added this word with this meaning.");
        }

        var word = Word.Add(
            userId.Value,
            senseId,
            storedText,
            storedMeaning,
            definitionEn,
            partOfSpeech,
            // A sense with no CEFR band still enters the pipeline; B1 is the
            // neutral default for content generation, and the level engine
            // corrects it from real performance.
            level ?? CefrLevel.B1,
            config,
            clock.GetUtcNow(),
            source,
            check);

        db.Words.Add(word);
        db.ActivityEvents.Add(ActivityEvent.Record(
            userId.Value, ActivityType.WordAdded, clock.GetUtcNow(),
            entityId: word.Id));
        ServerEvents.Add(db, userId.Value, AnalyticsEventNames.WordAdded, word.AddedAt,
            wordId: word.Id, eventId: AnalyticsEventId.From(AnalyticsEventNames.WordAdded, word.Id));

        try
        {
            await db.SaveChangesAsync(ct);
        }
        // Two taps on "add" arriving together: the duplicate check above passed
        // for both, and the index refused the second. It is the same answer,
        // reached a different way.
        catch (DbUpdateException e)
            when (UniqueViolation.On(e, "IX_words_UserId_SenseId"))
        {
            return Problems.Conflict(
                "WORD_ALREADY_ADDED",
                "You have already added this word with this meaning.");
        }

        return Results.Ok(ToResponse(word, config));
    }

    private static Task<bool> OwnsMeaningAsync(
        WordOsDbContext db, Guid userId, string senseId, string text,
        string meaning, CancellationToken ct, Guid? exceptWordId = null)
    {
        var foldedText = text.Trim().ToLowerInvariant();
        var trimmedMeaning = meaning.Trim();
        return db.Words.AnyAsync(w => w.UserId == userId
            && (exceptWordId == null || w.Id != exceptWordId)
            && (w.SenseId == senseId
                || (w.Text.ToLower() == foldedText && w.Meaning == trimmedMeaning)), ct);
    }

    private static Task<bool> MeaningIsCurrentAsync(
        WordOsDbContext db, Word word, CancellationToken ct) => db.Words.AnyAsync(
        w => w.Id == word.Id && w.UserId == word.UserId
            && w.SenseId == word.SenseId && w.Meaning == word.Meaning, ct);

    private static IResult MeaningChanged() => Problems.Conflict(
        "WORD_CHANGED", "This word changed while you were editing it. Reopen it and try again.");

    /// <summary>
    /// A part of speech this app can actually say, or nothing (ADR-075).
    /// </summary>
    /// <remarks>
    /// The checker is asked for one of a fixed list and generally returns one,
    /// but "generally" is not a contract and the field is stored rather than
    /// displayed once and forgotten: it decides how Speaking invites the word
    /// and how Spelling clues it. Anything unrecognised becomes empty, which
    /// every reader already handles — a lexicon row can lack one too.
    /// </remarks>
    private static string KnownPartOfSpeech(string? raw) =>
        raw?.Trim().ToLowerInvariant() switch
        {
            "noun" or "n" => "noun",
            "verb" or "v" => "verb",
            "adjective" or "adj" or "a" or "s" => "adjective",
            "adverb" or "adv" or "r" => "adverb",
            "pronoun" or "pron" => "pronoun",
            "preposition" or "prep" => "preposition",
            "conjunction" or "conj" => "conjunction",
            "determiner" or "det" => "determiner",
            "interjection" or "intj" => "interjection",
            "numeral" or "num" => "numeral",
            _ => string.Empty,
        };

    private static IResult LexiconMiss(string text) =>
        Problems.NotFound(
            "WORD_NOT_FOUND",
            $"'{text}' is not in the dictionary.");

    /// <summary>
    /// What the lexicon knows about a word, whatever meaning is being attached
    /// to it.
    /// </summary>
    /// <remarks>
    /// The level, the part of speech and the English definition are not the
    /// learner's to write: they drive which passages a word appears in, how
    /// Spelling clues it, and whether the level engine reads a failure as
    /// evidence. So a hand-written meaning is hung on a real entry whenever
    /// there is one to hang it on.
    ///
    /// <para>Returns null for a word the lexicon does not hold, which is no
    /// longer the end of the matter (ADR-075): the caller asks the checker for
    /// the same three facts instead. What used to keep <c>asdfgh</c> out of the
    /// pipeline was this returning null; what keeps it out now is the checker
    /// being asked whether it is a word.</para>
    ///
    /// <para>Resolved through <see cref="SurfaceForms"/> for the same reason
    /// <c>/define</c> is: the learner types the word as they met it. The
    /// commonest sense wins — <c>FrequencyRank</c> first — because it is only
    /// being asked for the word's grammar, not for its meaning.</para>
    /// </remarks>
    private static async Task<LexiconFacts?> ResolveLexiconAsync(
        string text,
        WordOsDbContext db,
        CancellationToken ct)
    {
        foreach (var candidate in SurfaceForms.CandidatesFor(text))
        {
            var entry = await db.ActiveLexicon
                .Where(l => l.TextNormalized == candidate)
                // A row that carries a CEFR band is worth more here than a
                // marginally commoner one that does not: the band is half of
                // what this lookup exists to find.
                .OrderBy(l => l.CefrLevel == null ? 1 : 0)
                .ThenBy(l => l.FrequencyRank)
                .ThenBy(l => l.SenseId)
                .FirstOrDefaultAsync(ct);

            if (entry is not null)
            {
                return new LexiconFacts(
                    entry.SenseId, entry.Text, entry.MeaningAr,
                    entry.DefinitionEn, entry.PartOfSpeech, entry.CefrLevel);
            }
        }

        return null;
    }

    /// <summary>
    /// The English senses of a word, spread across its parts of speech.
    /// </summary>
    /// <remarks>
    /// What the meaning checker is judged against (ADR-074), and the spread is
    /// the whole point.
    ///
    /// <para>Taking the commonest eight looked obviously right and was wrong,
    /// which is why it is worth the words: <c>book</c> has nine noun senses and
    /// three verb senses, and the nine nouns rank higher — so the checker was
    /// handed eight nouns, never learned that <c>book</c> is also a verb, and
    /// rejected a learner who wrote <c>يحجز</c>. That is precisely the meaning
    /// ADR-072 exists to let them write, refused by the feature meant to help
    /// them.</para>
    ///
    /// <para>So: a few per part of speech, commonest first within each. A
    /// learner who means the rare sense of a common word is still served,
    /// because the model is told the word has that part of speech at all —
    /// which is the thing it cannot guess and the thing it was missing.</para>
    /// </remarks>
    private static async Task<List<SenseRow>> SensesOfAsync(
        string text,
        WordOsDbContext db,
        CancellationToken ct)
    {
        var normalized = text.Trim().ToLowerInvariant();

        var rows = await db.ActiveLexicon
            .Where(l => l.TextNormalized == normalized
                        && l.DefinitionEn != null
                        && l.DefinitionEn != "")
            .OrderBy(l => l.FrequencyRank)
            .ThenBy(l => l.SenseId)
            .Select(l => new SenseRow(
                l.PartOfSpeech, l.DefinitionEn, l.MeaningArNormalized))
            // Bounded before grouping: a word with a long tail should not pull
            // its whole entry into memory to throw most of it away.
            .Take(40)
            .ToListAsync(ct);

        return rows
            .GroupBy(r => r.PartOfSpeech)
            .SelectMany(g => g.Take(3))
            .DistinctBy(r => (r.PartOfSpeech, r.DefinitionEn))
            .Take(10)
            .ToList();
    }

    /// <summary>One sense as the meaning checker is shown it.</summary>
    private sealed record SenseRow(
        string PartOfSpeech, string DefinitionEn, string MeaningArNormalized);

    /// <summary>
    /// The list the checker reads. Its order is the order of <paramref
    /// name="senses"/>, which is what lets the checker's answer — a number —
    /// name a row here.
    /// </summary>
    private static List<string> Describe(IReadOnlyList<SenseRow> senses) =>
        senses.Select(r => $"{r.PartOfSpeech}: {r.DefinitionEn}").ToList();

    /// <summary>
    /// The lexicon sense a learner's own Arabic names, if any (ADR-105).
    /// </summary>
    /// <remarks>
    /// In order of trust:
    /// <list type="number">
    /// <item>The learner's Arabic <i>is</i> a sense's Arabic. Decided here,
    /// without asking anyone.</item>
    /// <item>The checker names one — by number, validated against this list,
    /// because the model reports and this service decides (rule R2).</item>
    /// <item>The word has exactly one sense and the checker accepted the
    /// meaning. There is nothing to confuse it with — the commonest-sense bug
    /// needs a second sense to happen.</item>
    /// </list>
    /// Null when neither holds. The caller then uses the checker's own
    /// definition of the learner's meaning, and never the commonest sense's:
    /// a wrong definition is worse than none, because every generator reads
    /// it and nobody shows it to the learner to catch.
    /// </remarks>
    private static SenseRow? SenseForLearnerMeaning(
        string meaning,
        IReadOnlyList<SenseRow> senses,
        MeaningCheck verdict)
    {
        if (senses.Count == 0) return null;

        if (ExactSense(meaning, senses) is { } exact) return SameKind(exact, verdict);

        if (!verdict.Matches) return null;

        if (verdict.Sense is int n && n >= 1 && n <= senses.Count)
            return SameKind(senses[n - 1], verdict);

        return senses.Count == 1 ? SameKind(senses[0], verdict) : null;
    }

    /// <summary>
    /// The sense whose own Arabic is exactly this meaning, if any. Decided
    /// here, without asking anyone.
    /// </summary>
    private static SenseRow? ExactSense(
        string meaning, IReadOnlyList<SenseRow> senses)
    {
        var normalized = ArabicText.Normalize(meaning);
        return senses.FirstOrDefault(r =>
            r.MeaningArNormalized.Length > 0
            && r.MeaningArNormalized == normalized);
    }

    /// <summary>
    /// The sense, unless the checker says the learner's meaning is a
    /// different part of speech (ADR-129).
    /// </summary>
    /// <remarks>
    /// A sense's definition describes a word of its own kind. `associated =
    /// مرتبط` matched the row "past participle of associate — make a logical
    /// connection", which is the closest thing the lexicon has and is a verb;
    /// stored beside an adjective it teaches the verb. When the two disagree
    /// the checker's own definition of the learner's meaning is used instead.
    /// </remarks>
    private static SenseRow? SameKind(SenseRow sense, MeaningCheck verdict)
    {
        var said = CheckersPartOfSpeech(verdict);
        return said.Length == 0 || KnownPartOfSpeech(sense.PartOfSpeech) == said
            ? sense
            : null;
    }

    /// <summary>
    /// The part of speech the checker gave the learner's meaning, normalised,
    /// or empty when it gave none this app can label.
    /// </summary>
    private static string CheckersPartOfSpeech(MeaningCheck verdict) =>
        verdict.Matches ? KnownPartOfSpeech(verdict.PartOfSpeech) : string.Empty;

    /// <summary>
    /// What a word is stored with besides its meaning (ADR-131).
    /// </summary>
    private sealed record WordDescription(
        string DefinitionEn, string PartOfSpeech, CefrLevel? Level)
    {
        /// <summary>Every field present — the only state a word is stored in.</summary>
        public bool IsComplete =>
            !string.IsNullOrWhiteSpace(DefinitionEn)
            && !string.IsNullOrWhiteSpace(PartOfSpeech)
            && Level is not null;
    }

    /// <summary>
    /// Asks the checker until its answer is one to act on, at most
    /// <paramref name="attempts"/> times (ADR-131).
    /// </summary>
    /// <remarks>
    /// An outage still throws on the first attempt: retrying a service that is
    /// down only makes the learner wait longer for the same "not now".
    /// </remarks>
    private static async Task<MeaningCheck> CheckUntilFinalAsync(
        IAiContentService ai,
        MeaningCheckRequest request,
        int attempts,
        Func<MeaningCheck, bool> isFinal,
        CancellationToken ct)
    {
        var verdict = await ai.CheckMeaningAsync(request, ct);
        for (var i = 1; i < attempts && !isFinal(verdict); i++)
            verdict = await ai.CheckMeaningAsync(request, ct);
        return verdict;
    }

    /// <summary>
    /// "Not now": the checker could not be reached, or could not describe the
    /// meaning completely. Nothing was stored, and trying again is the answer.
    /// </summary>
    private static IResult MeaningCheckUnavailable() =>
        Problems.Unavailable(
            "MEANING_CHECK_UNAVAILABLE",
            "Could not check that meaning just now. Try again in a moment.");

    /// <summary>
    /// The band the checker gave the learner's meaning, or null when it gave
    /// none on the ladder.
    /// </summary>
    private static CefrLevel? CheckersLevel(MeaningCheck verdict) =>
        verdict.Matches
            ? CefrLevelExtensions.TryFromWire(verdict.Level?.Trim().ToUpperInvariant())
            : null;

    /// <summary>
    /// The checker's definition of the learner's meaning, or null when it
    /// gave none worth storing.
    /// </summary>
    private static string? CheckersDefinition(MeaningCheck verdict) =>
        verdict.Matches && !string.IsNullOrWhiteSpace(verdict.DefinitionEn)
            ? verdict.DefinitionEn.Trim()
            : null;

    /// <summary>
    /// Removes a word from the learner's vocabulary (ADR-071).
    /// </summary>
    /// <remarks>
    /// A state change rather than a <c>DELETE</c>, for reasons set out on
    /// <see cref="Word.Delete"/>: the learner sees it gone everywhere, the
    /// evidence stays for the Owner.
    ///
    /// <para>An open session that included this word is deliberately left
    /// alone. It finishes normally and simply applies nothing to the word —
    /// completion already handles a word that has moved on since the session
    /// opened (ADR-043), and a deleted word is that case. Tearing the session
    /// down instead would lose the answers the learner had already given on the
    /// <i>other</i> words in it.</para>
    ///
    /// <para>Idempotent: deleting an already-deleted word answers 204 rather
    /// than 404, because the second call is what a retried request looks like
    /// and the learner's intent is satisfied either way.</para>
    /// </remarks>
    /// <summary>
    /// Rewrites the Arabic meaning of a word the learner already owns.
    /// </summary>
    /// <remarks>
    /// The rule the product owner set: <i>the meaning may change, the word may
    /// not</i>. A learner who decides <c>create</c> is better written
    /// <c>يصنع</c> than <c>أنشأ</c> keeps every day of progress they have made
    /// on it. A learner who types <c>يحجز</c> is not editing <c>create</c> —
    /// that is <c>book</c>, and they are told so and offered the swap, which
    /// starts from the beginning because it is a different word (ADR-101).
    ///
    /// Two authorities answer "is this still the same word", in this order:
    ///
    /// <list type="number">
    /// <item>
    /// <b>The dictionary, when the wording is one of this word's own
    /// senses.</b> Then it is the dictionary's meaning, and the sense is
    /// adopted with its definition.
    /// </item>
    /// <item>
    /// <b>The checker, for any other wording.</b> It used to be asked only
    /// when the dictionary had never seen the wording, and a wording the
    /// dictionary filed under another word was refused outright — so
    /// <c>associated</c> could not be rewritten as مرتبط, which the
    /// dictionary files under <c>relatum</c> (ADR-130). An Arabic word is the
    /// meaning of many English ones. Only when the checker refuses it is the
    /// other word named, with the swap offered: that is the difference
    /// between "that is wrong" and "that is <c>book</c>".
    /// </item>
    /// </list>
    /// </remarks>
    private static async Task<IResult> ChangeMeaningAsync(
        Guid id,
        ChangeMeaningRequest request,
        ClaimsPrincipal principal,
        WordOsDbContext db,
        WordOsConfiguration config,
        IAiContentService ai,
        AttemptLimiter attempts,
        HttpContext http,
        TimeProvider clock,
        CancellationToken ct)
    {
        if (!MiniValidator.TryValidate(request, out var errors))
            return Results.ValidationProblem(errors);

        var userId = principal.UserId();
        if (userId is null) return Results.Unauthorized();

        var meaning = SearchTerm.Clean(request.Meaning);
        if (meaning.Length == 0)
            return Problems.BadRequest("BAD_MEANING", "Write a meaning.");

        // The skills come with it: every answer this endpoint gives projects the
        // word, and the projection reads the schedule of the skill it is on.
        var word = await db.Words
            .Include(w => w.Skills)
            .FirstOrDefaultAsync(w => w.Id == id && w.UserId == userId, ct);

        if (word is null)
            return Problems.NotFound("WORD_NOT_FOUND", "Word not found.");

        var now = clock.GetUtcNow();

        // ── The swap the learner agreed to ──────────────────────────────────
        if (request.ReplaceWithSenseId is { Length: > 0 } replacement)
            return await ReplaceWordAsync(word, replacement, db, config, now, ct);

        // Nothing to do, and worth saying so rather than writing an event that
        // records no change: the learner opened the field and pressed save.
        if (ArabicText.Normalize(meaning) == ArabicText.Normalize(word.Meaning))
            return Results.Ok(ToResponse(word, config));

        // ── What does the dictionary say this meaning belongs to? ───────────
        var normalized = ArabicText.Normalize(meaning);
        var textNormalized = word.Text.Trim().ToLowerInvariant();

        var matches = await db.ActiveLexicon
            .Where(l => l.MeaningArNormalized == normalized)
            .OrderBy(l => l.TextNormalized == textNormalized ? 0 : 1)
            .ThenBy(l => l.FrequencyRank)
            .ThenBy(l => l.SenseId)
            .Take(8)
            .ToListAsync(ct);

        var sameWord = matches.FirstOrDefault(
            l => l.TextNormalized == textNormalized);

        // The wording is real but the dictionary files it under another word.
        // Said only once the checker has refused it for this one (ADR-130):
        // an Arabic word is the meaning of many English ones — مرتبط is
        // `associated`, `related` and `connected` — so the dictionary naming
        // one of them is no evidence the learner is wrong about theirs.
        IResult AnotherWord()
        {
            // The meaning is real — it just belongs to somebody else. Naming
            // the word is the point: "that is wrong" leaves the learner
            // guessing, and they were not wrong, they were on a different word.
            var candidates = matches
                .GroupBy(l => l.TextNormalized)
                .Select(g => g.First())
                .Take(3)
                // Shaped as an ordinary word candidate — the client already
                // renders those, and the learner is choosing a word here just
                // as they do in the add sheet.
                .Select(l => new WordCandidateResponse(
                    l.SenseId,
                    l.Text,
                    l.MeaningAr,
                    l.DefinitionEn,
                    l.PartOfSpeech,
                    (l.CefrLevel ?? CefrLevel.B1).ToWire(),
                    IsSpellingSuggestion: false))
                .ToList();

            return Results.Json(
                new
                {
                    error = new
                    {
                        code = "MEANING_IS_ANOTHER_WORD",
                        message =
                            $"\u201c{meaning}\u201d is the meaning of "
                            + $"\u201c{candidates[0].Text}\u201d, "
                            + $"not of \u201c{word.Text}\u201d.",
                        candidates,
                    },
                },
                statusCode: StatusCodes.Status409Conflict);
        }

        if (sameWord is not null)
        {
            // Another sense of the same English word. The sense id travels with
            // the meaning so the stored English definition describes what the
            // learner now says the word means — but only if it is free: they
            // may already own this exact card.
            await using var serialised = await RowLock.AcquireAsync(db, "vocabulary", word.UserId, ct);
            if (!await MeaningIsCurrentAsync(db, word, ct)) return MeaningChanged();
            if (await OwnsMeaningAsync(db, word.UserId, sameWord.SenseId,
                    word.Text, sameWord.MeaningAr, ct, word.Id))
            {
                return Problems.Conflict(
                    "WORD_ALREADY_ADDED",
                    "You already have this word with that meaning.");
            }

            word.ChangeMeaning(
                sameWord.MeaningAr, MeaningSource.Lexicon, check: null, now,
                senseId: sameWord.SenseId,
                definitionEn: sameWord.DefinitionEn,
                partOfSpeech: sameWord.PartOfSpeech);

            await db.SaveChangesAsync(ct);
            return Results.Ok(ToResponse(word, config));
        }

        // ── The learner's own wording: the checker decides (ADR-130) ───────
        var senses = await SensesOfAsync(word.Text, db, ct);
        // The fallback when the checker leaves a field out, exactly as on
        // adding: the lexicon's, for this word. Never the word's current
        // values — those described the old meaning.
        var lexicon = await ResolveLexiconAsync(word.Text, db, ct);

        // The old definition described the old meaning (a word rewritten from
        // ثوب رهباني to عادة went on being taught as a robe, ADR-105), and so did
        // the part of speech and the band (ADR-130). All three are replaced,
        // from the checker's description of the new meaning — the whole of it
        // or nothing (ADR-131).
        WordDescription DescribeEdit(MeaningCheck v)
        {
            var sense = SenseForLearnerMeaning(meaning, senses, v);
            return new WordDescription(
                CheckersDefinition(v) ?? sense?.DefinitionEn ?? string.Empty,
                CheckersPartOfSpeech(v) is { Length: > 0 } said
                    ? said
                    : sense?.PartOfSpeech ?? lexicon?.PartOfSpeech ?? string.Empty,
                CheckersLevel(v) ?? lexicon?.CefrLevel);
        }

        if (attempts.CheckMeaning(userId.Value, http.Response) is { } limited) return limited;

        MeaningCheck verdict;
        try
        {
            verdict = await CheckUntilFinalAsync(
                ai,
                new MeaningCheckRequest(
                    word.Text,
                    Describe(senses),
                    word.PartOfSpeech,
                    meaning,
                    LearnerLanguage.From(http.Request),
                    KnownWord: true),
                config.MeaningCheckAttempts,
                v => !v.Matches || DescribeEdit(v).IsComplete,
                ct);
        }
        catch (Exception e) when (e is AiServiceException
                                      or HttpRequestException
                                      or TaskCanceledException)
        {
            // Same answer as on the way in (ADR-074): "not now". The word is
            // untouched, which is the state the learner already had.
            return Problems.Unavailable(
                "MEANING_CHECK_UNAVAILABLE",
                "Could not check that meaning just now. Try again in a moment.");
        }

        if (!verdict.Matches)
        {
            // Refused for this word. When the dictionary knows the wording
            // under another, naming that word — and offering the swap — is a
            // better answer than "wrong" (ADR-101).
            if (matches.Count > 0) return AnotherWord();

            return Results.Json(
                new
                {
                    error = new
                    {
                        code = "MEANING_REJECTED",
                        message = verdict.Note,
                        suggestions = verdict.Suggestions,
                        corrected = verdict.Corrected,
                    },
                },
                statusCode: StatusCodes.Status409Conflict);
        }

        // Accepted but not describable, even asked again: the word keeps
        // everything it had, as it would through an outage — never the new
        // meaning beside a description of the old one, or of nothing.
        var description = DescribeEdit(verdict);
        if (!description.IsComplete) return MeaningCheckUnavailable();

        await using var serialisedEdit = await RowLock.AcquireAsync(db, "vocabulary", word.UserId, ct);
        if (!await MeaningIsCurrentAsync(db, word, ct)) return MeaningChanged();
        if (await OwnsMeaningAsync(db, word.UserId, word.SenseId, word.Text, meaning, ct, word.Id))
            return Problems.Conflict("WORD_ALREADY_ADDED", "You already have this word with that meaning.");

        word.ChangeMeaning(
            meaning,
            MeaningSource.Learner,
            MeaningCheckResult.Approved,
            now,
            definitionEn: description.DefinitionEn,
            partOfSpeech: description.PartOfSpeech,
            cefrLevel: description.Level);

        await db.SaveChangesAsync(ct);
        return Results.Ok(ToResponse(word, config));
    }

    /// <summary>
    /// Removes this word and adds the sense the learner meant, from the start.
    /// </summary>
    /// <remarks>
    /// One transaction, because the two halves are one decision: a learner who
    /// agreed to "this is a different word, shall I swap them" must not end up
    /// holding both, or neither.
    ///
    /// The new word begins at Reading with nothing passed. That is not a
    /// penalty — it is the truthful statement that they have never been tested
    /// on it. The old word is soft-deleted like any other (ADR-071), so the
    /// Owner can still see the journey it had.
    /// </remarks>
    private static async Task<IResult> ReplaceWordAsync(
        Word word,
        string senseId,
        WordOsDbContext db,
        WordOsConfiguration config,
        DateTimeOffset now,
        CancellationToken ct)
    {
        if (CustomSenses.IsCustom(senseId))
            return Problems.BadRequest("BAD_SENSE", "That is not a dictionary meaning.");

        // `LexiconEntries`, not `ActiveLexicon`, for the same reason the add
        // path resolves that way (ADR-096): a sense id is exact, and a learner
        // who opened the dialog before the edition moved should not be told
        // their choice no longer exists.
        var entry = await db.LexiconEntries
            .FirstOrDefaultAsync(l => l.SenseId == senseId, ct);

        if (entry is null)
        {
            return Problems.NotFound(
                "WORD_NOT_FOUND",
                "That word and meaning are not in the dictionary.");
        }

        await using var serialised = await RowLock.AcquireAsync(db, "vocabulary", word.UserId, ct);
        if (!await MeaningIsCurrentAsync(db, word, ct)) return MeaningChanged();
        if (await OwnsMeaningAsync(db, word.UserId, entry.SenseId,
                entry.Text, entry.MeaningAr, ct, word.Id))
        {
            return Problems.Conflict(
                "WORD_ALREADY_ADDED",
                "You have already added this word with this meaning.");
        }

        word.Delete(now);

        var replacement = Word.Add(
            word.UserId,
            entry.SenseId,
            entry.Text,
            entry.MeaningAr,
            entry.DefinitionEn,
            entry.PartOfSpeech,
            entry.CefrLevel ?? CefrLevel.B1,
            config,
            now,
            MeaningSource.Lexicon);

        db.Words.Add(replacement);
        db.ActivityEvents.Add(ActivityEvent.Record(
            word.UserId, ActivityType.WordAdded, now, entityId: replacement.Id));
        ServerEvents.Add(db, word.UserId, AnalyticsEventNames.WordAdded, now,
            wordId: replacement.Id, props: new { replaced = true },
            eventId: AnalyticsEventId.From(AnalyticsEventNames.WordAdded, replacement.Id));

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e)
            when (UniqueViolation.On(e, "IX_words_UserId_SenseId"))
        {
            return Problems.Conflict(
                "WORD_ALREADY_ADDED",
                "You have already added this word with this meaning.");
        }

        return Results.Ok(ToResponse(replacement, config));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        ClaimsPrincipal principal,
        WordOsDbContext db,
        TimeProvider clock,
        CancellationToken ct)
    {
        var userId = principal.UserId();
        if (userId is null) return Results.Unauthorized();

        // `IgnoreQueryFilters` so that a repeat of this very request finds the
        // row it already deleted instead of 404-ing on it. Still scoped to the
        // caller's own id: another learner's word is not addressable.
        await using var serialised = await RowLock.AcquireAsync(db, "vocabulary", userId.Value, ct);
        var word = await db.Words
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(w => w.Id == id && w.UserId == userId, ct);

        if (word is null)
            return Problems.NotFound("WORD_NOT_FOUND", "Word not found.");

        if (word.State != WordState.Deleted)
        {
            word.Delete(clock.GetUtcNow());
            await db.SaveChangesAsync(ct);
        }

        return Results.NoContent();
    }

    private static async Task<IResult> ListAsync(
        string? state,
        // The skill a word is waiting at: one stage of the journey (ADR-148).
        string? skill,
        string? q,
        // Nullable so the parameters are genuinely optional: a minimal API
        // rejects a missing non-nullable query value outright, which would
        // make `/api/words` itself a 400.
        int? page,
        int? pageSize,
        // The row to start from, in place of `page`. My Words loads twenty and
        // then ten at a time as the learner scrolls (ADR-127), and those pages
        // are not one size, so `page * pageSize` cannot say where the next one
        // starts. It also lets the client step back by the rows it deleted
        // itself, instead of skipping the word that slid into the gap.
        int? offset,
        ClaimsPrincipal principal,
        WordOsDbContext db,
        WordOsConfiguration config,
        CancellationToken ct)
    {
        var userId = principal.UserId();
        if (userId is null) return Results.Unauthorized();

        // A learner with a thousand words must not receive a thousand rows
        // (Part 3 §37); a client asking for an absurd page size does not get
        // to decide otherwise.
        var paging = Page.From(page, pageSize, maxSize: 100);
        var skip = offset is { } start ? Math.Max(0, start) : paging.Offset;

        // Always scoped to the caller's own id from the token. A word id or
        // user id from the request is never trusted (docs/07-SECURITY.md §4).
        //
        // The skills are part of the response, so they are loaded here — EF does
        // no lazy loading, and reading an unloaded navigation would silently
        // report every word as having no pipeline at all.
        var query = db.Words.Include(w => w.Skills).Where(w => w.UserId == userId);

        if (!string.IsNullOrWhiteSpace(state))
        {
            if (!Enum.TryParse<WordState>(state, ignoreCase: true, out var parsed))
                return Problems.BadRequest("INVALID_STATE", "Unknown word state.");
            query = query.Where(w => w.State == parsed);
        }

        if (!string.IsNullOrWhiteSpace(skill))
        {
            if (!Enum.TryParse<SkillType>(skill, ignoreCase: true, out var at) || !Enum.IsDefined(at))
                return Problems.BadRequest("INVALID_SKILL", "Unknown skill.");
            query = query.Where(w => w.State == WordState.Learning && w.CurrentSkill == at);
        }

        // Searching your own vocabulary (Part 2 §46) — over the word and its
        // meaning, because a learner looking for "بحث" is looking for the same
        // row as one typing "research". Parameterised by EF Core; the term
        // never becomes SQL text.
        var term = SearchTerm.Clean(q);
        if (term.Length > 0)
        {
            if (term.Length > 64)
            {
                return Problems.BadRequest(
                    "QUERY_TOO_LONG", "Search term is too long.");
            }

            query = query.Where(w =>
                EF.Functions.ILike(w.Text, $"%{term}%") ||
                w.Meaning.Contains(term));
        }

        // Counted before paging: the client shows "12 words", not "12 on this
        // page", and needs to know whether there is more to fetch.
        var total = await query.CountAsync(ct);

        // The id breaks ties. Words added in one request can share a timestamp,
        // and PostgreSQL owes nothing about the order of equal rows — so
        // without it, two pages could each return the same word and neither
        // the one it displaced.
        var items = await query
            .OrderByDescending(w => w.AddedAt)
            .ThenByDescending(w => w.Id)
            .Skip(skip)
            .Take(paging.Size)
            .ToListAsync(ct);

        return Results.Ok(new
        {
            items = items.Select(w => ToResponse(w, config)).ToList(),
            total,
            page = paging.Index,
            pageSize = paging.Size,
            hasMore = (long)skip + paging.Size < total,
        });
    }

    /// <summary>
    /// One word with its full history.
    /// </summary>
    /// <remarks>
    /// Scoped to the caller's own id: a word id from another learner is not
    /// addressable, and returns 404 rather than 403 so the id itself reveals
    /// nothing (docs/07-SECURITY.md §4).
    /// </remarks>
    private static async Task<IResult> DetailAsync(
        Guid id,
        ClaimsPrincipal principal,
        WordOsDbContext db,
        WordOsConfiguration config,
        CancellationToken ct)
    {
        var userId = principal.UserId();
        if (userId is null) return Results.Unauthorized();

        var word = await db.Words
            .Include(w => w.Skills)
            .Include(w => w.Events)
            .FirstOrDefaultAsync(w => w.Id == id && w.UserId == userId, ct);

        if (word is null)
            return Problems.NotFound("WORD_NOT_FOUND", "Word not found.");

        var response = ToResponse(word, config);

        return Results.Ok(new
        {
            response.Id,
            response.SenseId,
            response.Text,
            response.Meaning,
            response.DefinitionEn,
            response.PartOfSpeech,
            response.CefrLevel,
            response.State,
            response.CurrentSkill,
            response.AddedAt,
            response.NextEligibleAt,
            response.ExposureCount,
            response.Skills,
            events = word.Events
                .OrderBy(e => e.CreatedAt)
                .Select(e => new WordEventResponse(
                    e.Type.ToWire(), e.Skill?.ToWire(), e.CreatedAt))
                .ToList(),
        });
    }

    private static WordResponse ToResponse(Word w, WordOsConfiguration config) =>
        new(w.Id, w.SenseId, w.Text, w.Meaning, w.DefinitionEn, w.PartOfSpeech,
            WordForms.FormKey(w),
            w.CefrLevel.ToWire(),
            w.State.ToWire(),
            w.CurrentSkill?.ToWire(),
            w.AddedAt,
            // When the word is due next: the schedule of the skill it is
            // currently on, and nothing once it has matured.
            w.CurrentSkill is null
                ? null
                : w.SkillState(w.CurrentSkill.Value).AvailableAt,
            w.ExposureCount,
            w.Skills
                // Pipeline order, not the enum's declaration order. The two
                // disagreed the day Writing moved behind Spelling, and every
                // word's journey was drawn in the old sequence while the app
                // ran the new one (ADR-087, ADR-092).
                .OrderBy(s => config.PipelinePosition(s.Skill))
                .Select(s => new WordSkillResponse(
                    s.Skill.ToWire(), s.Status.ToWire(),
                    s.AvailableAt, s.Attempts, s.PassedAt))
                .ToList());
}
