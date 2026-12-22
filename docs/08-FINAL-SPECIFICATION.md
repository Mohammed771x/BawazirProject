# WordOS — Final Specification

> **What the finished application does**, section by section, as built and verified.
> This is the reference: where an older document describes an intention, this one
> describes the behaviour. Every rule here is enforced in code and pinned by a test.
>
> Companions: [`03-DECISIONS.md`](03-DECISIONS.md) for *why* each judgement went the
> way it did · [`04-DATA-MODEL.md`](04-DATA-MODEL.md) for the schema ·
> [`05-API-CONTRACT.md`](05-API-CONTRACT.md) for the wire · [`06-PLACEMENT-ALGORITHM.md`](06-PLACEMENT-ALGORITHM.md)
> for the placement mathematics · [`07-SECURITY.md`](07-SECURITY.md) for the threat model.

---

## 1. What the product is

A vocabulary application for Arabic speakers learning English, in which a word is not
a row in a list but an **entity with a lifecycle**. A learner adds a word *with the
meaning they intend*, and that exact sense is then validated across five skills with a
spaced gap between each:

```
Reading ─2d→ Listening ─2d→ Speaking ─2d→ Spelling ─2d→ Writing
        → MATURE → ACTIVE (reused in generated content, least-exposed first)
        → ARCHIVE (never deleted; only when the learner outgrows it)
```

Equally, the MVP is an **algorithm-validation experiment**: every meaningful action is
recorded, so the pipeline's effect can be measured rather than assumed.

### The nine rules

| # | Rule | Where it lives now |
|---|------|--------------------|
| R1 | No business logic in Flutter — the client renders server-provided state | Every eligibility, pass/fail and level decision is a C# decision; the client asks |
| R2 | AI never mutates state — it returns structured observations, the backend decides | No AI response carries a `passed` field for a prompt change to start filling in (ADR-015) |
| R3 | Nothing tunable is hard-coded | `WordOsConfiguration` — gaps, targets, thresholds, windows, counts |
| R4 | Server-side persistence only | The device owns exactly two things: UI language and theme (ADR-010) |
| R5 | Failing one skill never resets the others | Only the failed skill is rescheduled |
| R6 | User-selected level ≠ system-validated level | Only the validated level drives progression and archiving |
| R7 | The backend shuffles answer options | Options arrive shuffled and without the key |
| R8 | Exposure count is a priority signal, never a limit or a delete trigger | It orders reuse; it never withholds or retires a word (ADR-006, ADR-018) |
| R9 | Weekly Review measures only | It writes no pipeline state (ADR-023 draws the same line for Practice) |

---

## 2. The system

```
Flutter (iOS/Android)          ASP.NET Core 10                  Python FastAPI        Google
┌────────────────────┐  HTTPS  ┌──────────────────────┐  token  ┌──────────────┐     ┌────────┐
│ Riverpod, go_router├────────►│ Api → Infrastructure ├────────►│ prompts,     ├────►│ Gemini │
│ WordOsApi contract │  JWT +  │  → Application       │ X-Service│ JSON schemas │     └────────┘
│ no business rules  │ refresh │  → Domain            │  -Token  └──────────────┘
└────────────────────┘         └──────────┬───────────┘
                                          │ EF Core 10
                                    ┌─────▼──────┐
                                    │ PostgreSQL │  learners, words, sessions,
                                    │     17     │  events, 175,778-row lexicon
                                    └────────────┘
```

The Gemini key exists only in the Python service's environment. The Flutter client
cannot reach Gemini, and no client request can make the backend call it with
attacker-chosen text.

---

## 3. Getting in

**Register** — name, email, phone, password. Argon2id, never plain text. The response
carries an access token and a rotating refresh token; refresh reuse is detected and
revokes the family.

**Sign in** — the same pair. A learner whose access token expires mid-session is
refreshed transparently and never loses their place.

**Sign out** — clears the session on the device first and revokes on the server
afterwards, so a slow network cannot make the button look dead. It lands on the
**login form**, from which the learner can sign in as somebody else or create an
account — never back on the product tour, which is for a device that has never had an
account (ADR-035's sibling fix; the tour is marked seen on sign-out).

**Roles** — `User` and `Owner`. The Owner area is guarded in the router *and* refused
by the API; hiding a menu item is not access control.

---

## 4. Onboarding

1. **Product tour** — three slides, shown once per installation.
2. **Interests** — a preset grid plus free-text entry. They steer what generated
   passages are *about*, never how hard they are.
3. **Placement test** — eight questions, adaptive, and the only thing that sets the
   starting levels.
4. **Guided tour** (ADR-128) — the first time each screen is seen, the screen goes
   dark around one element at a time with a sentence on what it is for. Before the
   first placement question it says the test is required and its result is not final —
   a level that feels hard is lowered in Settings. Shown once per installation;
   Settings → Help → Replay the app tour shows it again.

### Placement (full detail in [`06-PLACEMENT-ALGORITHM.md`](06-PLACEMENT-ALGORITHM.md))

* **Eight questions** — three Reading, three Listening, one Speaking, one Writing
  (ADR-098). Spelling is not part of it: its four items only ever chose between letter
  tiles and free typing, which the first real spelling session settles anyway.
* **Rasch (1PL) with EAP ability estimation** over an item bank whose difficulties are
  expert-assigned on the CEFR ladder (`StepLogits = 0.5`, `PriorMean = -0.25`).
* **It opens easy and never runs uphill.** The first item is the easiest available, the
  ladder reaches at most one band above the current estimate, and it never offers a
  question harder than one just missed — so a struggling learner is never walked upward
  until they fail (ADR-027, ADR-098).
* **The two one-question skills are asked last** and are pitched at what Reading and
  Listening already showed, because one answer opened at the floor would place every
  learner at the floor. Their band is estimated against a prior re-centred on that
  evidence and their confidence from their own single answer, so both rows are shown as
  provisional (ADR-098).
* **Reading and Listening are key-matched** — no AI is involved in scoring them.
  **Speaking and Writing are evaluated by the AI**, because there is no fixed answer to
  match; a productive skill cannot be placed until the learner has actually produced
  language (ADR-026).
* Speaking items arrive as `SPOKEN` and are answered with the microphone.
* **Every question ends when the learner leaves it** (ADR-058). Answering, restarting,
  finishing or leaving the screen stops the clip and closes the microphone, and each
  question builds its own answer field — so nothing typed, heard or recorded on one
  question follows the learner to the next. A result the recogniser was still preparing
  when the microphone stopped is recognised as belonging to the question it was spoken
  for, and dropped.
* **The result is phrased as an estimate, not a verdict.** The learner is told where
  their practice will start, before any band is shown; nothing says "you are a
  beginner".
* Levels are per skill and independent. Spelling carries no level of its own — its
  content follows Reading (ADR-008, ADR-017).

---

## 5. Adding a word

The learner types into one field, **in English or in Arabic**:

* **English** — prefix search over the lexicon. Typing `bo` offers every sense whose
  word starts with those letters, each with its own Arabic meaning, definition, part of
  speech and CEFR band.
* **Arabic** — the *meanings* are searched and the English words that carry them come
  back: `يذهب` → `go`. Diacritics, tatweel and the alef/ya/ta-marbuta families are
  folded on both sides, because Arabic WordNet vocalises 45,000 of its glosses and
  nobody types the marks (ADR-034).
* **The forms of a word are words.** `went`, `gone`, `going`, `taken`, `walked`,
  `mice`, `children` and `women` are entries in their own right, each saying what it
  is — *past tense of "go"* / *(الماضي)* — so a learner can add and practise a form
  as its own vocabulary item (ADR-045). Where the past and the participle share a
  spelling — `played`, `said` — both are offered, because "I played" and "I have
  played" are two things to learn (ADR-046); where only one role is real, only that
  one appears (`beaten` is never the past of `beat`). English has no future form to
  add: "will play" is `will` plus the base. A plural that is just the word plus `s`
  is not a word: no `books`, no `cities`. One-letter words (`a`, `I`) are matched exactly;
  and the 167 closed-class words WordNet does not carry — pronouns, articles,
  auxiliaries, modals, prepositions, conjunctions, question words — are authored into
  the lexicon and ranked ahead of their homographs, so `are` is the verb and not a unit
  of area (ADR-033).

**The learner picks a sense, not a word.** `book = كتاب` and `book = يحجز` are two
different vocabulary items with two different pipelines, because they are two different
synsets (ADR-012). When a sense is chosen the request body is a lookup key: the stored
lexicon row is what gets copied, and a forged level or definition is discarded.

### Three ways a word gets its meaning

The Arabic glosses are a machine join of three datasets and it shows — `sell` offers
"أَقْنَعَ بِـ" before "باع". So the lexicon's answer is offered first and is not the only one.

1. **A lexicon sense**, as above.
2. **A meaning the learner writes** (ADR-072). Offered under the list of meanings, for
   when none of them is right. It must be Arabic — every skill marks answers against
   this string — and **it is checked by the AI before it is stored** (ADR-074), which no
   other path is: this is the one place a learner's own words enter the pipeline, and a
   wrong or misspelled meaning is not cosmetic but five sessions asking the wrong
   question. A disagreement comes back as a conversation, not an error: what the checker
   thinks the word means, up to three meanings it would accept as tappable chips, and a
   spelling correction offered rather than applied. **The learner may still insist**, and
   that is recorded — the feature exists because an automated source of meanings was
   wrong often enough to be unusable, and replacing it with a model nobody can get past
   would be the same mistake wearing a different hat.
3. **The meaning the passage gave it** (ADR-073). Tapping a word while reading adds it
   with the sense it carried *in that sentence*, read from the glossary the server stored
   when it generated the passage — never guessed at by the client.

**A word the dictionary has never heard of can still be added** (ADR-075). The lexicon
has holes — anything newer than its datasets, anything too specialised for them — and the
word a learner most wants is disproportionately one of them. Writing a meaning for such a
word is offered exactly as it is for a known one; what changes is who answers the three
questions the pipeline needs. The checker supplies the CEFR band, the part of speech and
the English definition, and is asked one more thing first: **is this English at all?**

`asdfghjkl` is refused. Unlike a contested meaning that refusal cannot be overridden —
nothing downstream can teach a string that is not a word — so what the learner gets
instead is the spelling the checker thinks they meant, one tap from being tried:
`recieve` comes back offering `receive`. A word the lexicon *does* hold is never
re-judged; a model does not get to refuse a dictionary entry.

**Removing a word is the learner's to do** (ADR-071), by swiping the row in My Words or
from the word's own screen, with a confirmation — five skills and eight days of waiting
can sit behind one. It leaves every list and no session asks about it again; adding it
back starts a fresh journey from Reading.

---

## 6. The five skills

Every session is generated server-side, stored, and replayed on resume — so a crash, a
backgrounded app or a lost connection returns the learner to where they were rather
than to a different passage. A session **records the words it is for** when it starts,
so resuming one returns the same words even for Speaking, which is a conversation and
has no items to recover them from (ADR-039).

### Shared behaviour

* **The learning loop.** A wrong answer sends *the word* to the back of the queue, up
  to three attempts; a first-attempt miss still fails that word for that skill. A
  comprehension question is asked once — the answer has already been shown, so asking
  again teaches nothing (ADR-031).
* **Level control.** The learner can change the level of the session from inside it.
  Reading and Listening **re-tell the same passage** at the new level rather than
  generating a different one, and their questions are regenerated with it — but only
  before the questions begin (ADR-030). Speaking and Writing have no passage to
  re-tell, so their level changes at any point and applies to what happens next: the
  tutor's reply, or the rewrite. In a conversation the band is spelled out for the
  model rather than named — A1 is short sentences of the commonest words with one
  clause, C2 is fully idiomatic — so dropping the level makes the *very next line*
  easier (ADR-044). Spelling has no level of its own (ADR-008).

  The choice **writes through to the learner's profile immediately**, so Settings and
  the Hub show it the moment they look (ADR-038) — and it moves the *user-selected*
  level only. The validated level is earned from performance, and a tap is not
  performance (R6).
* **Typography and direction.** English content is pinned left-to-right whatever the
  interface language is; Arabic meanings render right-to-left. The header carries the
  skill and its level badge at reading size.
* **Audio stops at every section change** — leaving the passage, moving between
  questions, completing, re-levelling. A clip still playing over the questions hands
  out answers.

### Reading

A generated passage at the learner's level, **titled** by the generator, containing the
session's target words — each in the shape the learner is practising (ADR-047). A word
added as the past participle appears as the past participle; a noun whose plural is
just an `s` may appear either way, because `book` and `books` are one word; a noun whose
plural is a different word (`mouse` → `mice`) appears exactly as given, because the
plural is a separate vocabulary item they have not been taught. Active words reused in
the passage follow the same rule. Then five comprehension questions, then one question per target
word about *that use of it*, not the dictionary entry.

**The four options are written at the learner's level** (ADR-088). Up to A2+ they are
Arabic meanings; from B1 to B2 they are plain-English definitions written for that
sentence; at B2+ and above they are dictionary definitions. One register per question,
never mixed — a single line in the other script would identify itself. The same applies
to Listening, and to a passage re-told at another level: the options move with the text.

Every word of the passage is tappable and answers instantly with the meaning it carries
**in that sentence** plus its part of speech, because the generator glosses its own
passage as it writes it (ADR-029) — and a **re-told** passage is glossed exactly the
same way, so changing the level does not turn taps back into dictionary lookups
(ADR-039). Any tapped word can be added to the pipeline on the spot.

**Length is the length of the exam text it stands in for** — 80 words at A1 up to 720
at C2, every half-step in between, with sentences that lengthen with the band (ADR-066).
**The learner's interests are the lowest priority in the prompt**, not the first
instruction: the target words must appear the way a fluent writer would really use them,
and a passage on the wrong subject is preferred to one that bends a word to fit a topic.
The interests are never named back at the learner.

**A word question's four options are written for that word, from its own sentence**
(ADR-084). The wrong ones used to be the *other target words' meanings*, so the questions
of a session shared one set of answers: each one answered correctly removed an option
from every question still to come, and the last word could be answered without reading
it. The generator now writes three wrong meanings per word against the sentence it lives
in, matched to the correct meaning's register so the answer cannot be spotted by style
alone; the old pool survives only as a top-up when the generator returns nothing usable,
because a question with two options is worse than one with a weak distractor. This
applies to Reading and Listening. The Speaking warm-up keeps the old scheme deliberately
— it measures nothing.

Reading answers in **two steps**: tapping an option chooses it and sends nothing, and
**Check** is what submits — a mis-tap therefore costs nothing, and the choice can be
changed until it is checked. The verdict arrives with Check, and **Next** replaces it.
The passage stays reachable while the questions run: a book icon in the header puts the
text back on screen and returns to the same question, without unlocking the level or
losing an answer (ADR-064). Both are Reading only — Listening's clip must not come back
mid-question, and its options stay single-tap.

### Listening

The same generated material, heard and not seen. Passage length scales with level and
is shorter than Reading's.

**The clip waits to be started.** The screen names the clip first — an exam prints a
title above its listening section for the same reason — and the learner presses play
when they are ready.

**The icon states what the next tap does** — pause while it plays, the ordinary play
triangle once paused, replay only at the true end — and **the line beneath it states
where things stand**: *Playing*, *Paused*, *Finished* (ADR-080, ADR-082).

**The position is the word.** The engine reports each word as it begins, so the bar
crosses the track a word at a time, pausing keeps the word it reached, and continuing
re-enters the sentence there rather than at its beginning. The audio stays whole: only
the *first* sentence of a resumed run is entered part-way, and a resumed offset is
snapped back to a word start, because speaking word by word would give the same
precision and turn the clip into dictation (ADR-082).

**A clock replaces the sentence count.** Elapsed and total, both **estimated** — a
text-to-speech voice has no file and no duration to report — and both read off the same
playhead, so they cannot disagree with the bar. The speaking rate behind them is measured
as the clip runs and smoothed, so the total settles rather than lurches. The track's
unplayed part is drawn strongly enough to show where the clip ends.

The sentence a word question is about sits beside it as **the same player in a smaller
card**: it waits to be asked, pauses and continues at the word, carries its own clock and
track, goes back to the start, and switches speed in place. One engine drives both
(`ClipPlayback`), so they cannot drift apart again.

**A word can be heard at both speeds everywhere it can be heard at all** — the word list,
a word's detail page, the weekly review, the tap-a-word lookup sheet, the Speaking warm-up
and the placement test (ADR-083).

On every question **about a target word** — not the comprehension questions, which have
no word of their own — the word can also be heard **on its own, at both speeds**.

**And in Listening it is heard and never seen** (ADR-085). The question does not name it
— it arrives as a key and is asked as *"What does the word you just heard mean here?"* —
the control that plays it is labelled *Play audio* rather than with the word, and no
tooltip carries the spelling either. The whole task is that the learner works from sound
and context; printing the word turns the exercise into reading with audio attached. The
spelling appears only once the item has been answered, in the explanation and on the
result screen, where the measurement is over. Reading is unchanged: there the word is
already on screen, underlined in its sentences, and naming it is how the learner knows
which word is being asked about. Listening
is the one skill where the word never arrives in isolation, and a learner who did not
catch it is otherwise being tested on hearing rather than on meaning. The sentence
around it is not repeated: that sentence is the test (ADR-081).

In the result area the recording comes back as a play/stop/slow control, ordered
answers → audio → transcript, and never autoplays while the learner reads their score.
A device with no speech engine falls back to the transcript and says so — from the
moment the learner asks for audio, which is now the first moment the app knows.

### Speaking

Opens with a **warm-up**: each word of the session with four meanings, shuffled and
marked server-side. A miss returns to the end of the loop and the warm-up ends only
when every word has been recalled once. It measures nothing — no attempt, no event, no
level moves — because its only job is that nobody walks into a conversation about words
they cannot recall (§26). No words due means no warm-up.

Then a **conversation**, not a list of questions: a tutor that reacts to what was said
and steers toward the remaining words — by working backwards from each word to a
situation where a person would really say it, changing the subject when the current one
cannot carry it, and never bolting "try to use this word" onto an unrelated question
(ADR-040). The learner's interests choose between the situations a word could live in;
they never force a word somewhere it does not belong. Answering without the word is a
good answer, and the word gets another opening later. The microphone is **push-to-talk** — the tutor
greets, the mic stays off, the learner presses to speak, speaks for as long as they
like with no silence cut-off, and presses again when done (ADR-028). A **bin** sits
beside it while they are talking: it throws the recording away and offers the
microphone again, so a fumbled sentence never has to be sent (ADR-059).

During the conversation the tutor tracks what has actually been said: once a word has
been used in a sentence of the learner's own, it drops off the list and the tutor moves
to the next one — **even if the sentence is wrong**, because moving on is about *use* and
how well it was used is judged at the end (ADR-041). Naming a word — "let me use *hook*
in a sentence" — is not using it, and does not (ADR-040).

The conversation is about **the words the session was opened for**, and only those. A
word that reaches Speaking while it is open — added by the learner, or finished
elsewhere — waits for the next conversation (ADR-039, ADR-050).

The tutor knows what each of those words *is*: the past tense, a plural, or the plain
word (ADR-047), so the question it asks can actually be answered with the form being
practised. And when the learner reaches for a word and gets the form wrong — "I **go**
to my village every year" where the word is `went` — it names the step they missed
rather than repeating the word at them: *"Almost — I need the past tense: 'went'."* It
stays on that word and lets them try the same idea again (ADR-050).

Every practising turn ends by saying which word to use: *Try to use the word "…" in your
answer.* The learner cannot see the list, and guessing which word is wanted is not the
exercise. When the last word lands the tutor closes instead: what they did well, and
goodbye — never another question about a word they have just finished (ADR-042).

Judgement happens **once, at the end, on the whole conversation** (ADR-019), one verdict
per word:

* **used, meant correctly, understandable, no grammar breakdown → passes.** Ordinary
  grammar slips are recorded and ignored: "I research about AI yesterday" has the wrong
  tense, the right meaning, and passes (§32).
* **wrong meaning, or grammar broken enough to obscure it → fails**, and that word alone
  comes back in Speaking after the usual gap. Nothing else about the word is disturbed
  (rule R5).

Whether a word was used at all is read from the transcript, which cannot be wrong about
it; the model is asked only whether a word that appears was being *named* rather than
used. Only the quality of the use is the judge's call.

**What counts as saying it** (ADR-049). The word has to be there as a whole word —
`booking` and `bookshop` are not `book`, and the tutor asks again. But a plain noun's
regular plural *is* the word: answer "I read three **books**" and `book` is done, because
`book` and `books` are one word to a learner and asking again reads as not listening.
Anything else is a different word with a pipeline of its own — `mice` is not `mouse`
(ADR-045), and `researched` is not `research`. Whether the plural counts is the same
fact the passage checks before writing one (ADR-047). A spelling the learner holds
twice — `book` the object and `book` the verb (ADR-046) — is one thing to say: said
once, both move on.

**The result is a lesson, not a scoreboard** (ADR-048), and it is written **to** the
learner rather than about them — "you used it well", never "the learner used" (ADR-059).
Every word comes back with what
the learner did with it, why it was wrong when it was, that it returns another day, their
own words quoted, and one English sentence to copy — in their language, at their level. A word passes on substantial use, not on mention
(ADR-016). **Pronunciation is never scored**: the transcript comes from speech
recognition, so a "mispronunciation" is indistinguishable from a recogniser error
(ADR-020).

### Writing

The **last** skill in the pipeline (ADR-087). It is the only one that asks the learner
to produce the written word unaided, so it comes after Spelling: by the time a sentence
is asked for, the spelling is no longer in question, and what Writing measures is use.

One sentence per word, alternating between a plain instruction and one that asks for a
sentence about the learner's own life. **From B1 up the instruction is given in
English** (ADR-088) — a learner about to write English has already started in it —
while the buttons and headings around it stay in the interface language. Below B1 the
instruction is scaffolding and stays in the learner's own language. The AI reports observations — was the word used,
with the intended meaning, in a grammatically appropriate position, understandably —
and **the domain decides**: a small grammar slip never fails correct usage (§32).

The learner is then shown their own sentence **as a writer at their level would put
it** — same idea, same content, raised or simplified to match the band, with the target
word kept. This is what the level control on this screen is for, and it is not a
grammar correction: the same sentence comes back plainer at A2 and more elaborate at
C1, and the card says "Your sentence at B2" rather than anything resembling a red pen
(ADR-038).

### Spelling

The word is written from a clue, exactly as the learner added it — Spelling never
varies the form, because here the spelling *is* the question (ADR-047). It is assembled
from **letter tiles at every level**, never typed: a phone keyboard autocorrects,
predicts and completes, so a text field measures the keyboard rather than the learner
(ADR-100). An advanced learner is stretched by the hint ladder below, which cannot be
autocompleted. The tile pool holds decoys, so finishing the pool is not the same as spelling the word — and
it holds a **space** tile for a two-word entry like *alarm clock*, which otherwise could
not be spelled at all. Spelling is judged on the letters, not the spacing: `alarmclock`
and `alarm clock` both count (ADR-042).

The clue is the first rung of a **hint ladder**, and every press of "hint" steps down
exactly one rung (ADR-032):

```
dictionary definition → simplified definition → synonym → translation → number of letters
```

Where a learner joins depends on their level — C1 at the top, B2 one down, B1 at the
synonym, A1/A2 at the translation — because a full WordNet definition is often harder
than the word it defines. Rungs with nothing to say are skipped; the translation is
always present, so the ladder can never come back empty; and nothing above the entry
rung is ever shown.

### When nothing is due

A **practice** session: real generated content, no vocabulary attached, and it writes
no pipeline state at all (ADR-023). The learner keeps the habit without the schedule
being falsified.

---

## 7. Levels

Two numbers per skill, and they never mean the same thing:

* **User-selected** — what the learner chose in Settings or in a session. It changes
  what the content *is*, and nothing else.
* **System-validated** — earned from performance over an evidence window: at least 14
  sessions, promotion above 85%, demotion below 70%. Only this may drive progression
  and archiving (R6).

**Archiving.** A word is retired when the learner has visibly outgrown it: its band sits
four ladder steps (two full CEFR bands) below the *weakest* validated skill, and it has
actually been met in content at least three times (ADR-013). Archived is not deleted —
the word, its history and its events remain, and the Owner can still read them.

---

## 8. Weekly Review

The challenge asks about words the learner met **a week ago or longer**, answered by
selection with auto-advance — they choose and it moves on, with a pause long enough to
see the answer.

**A word ripens before it is asked about** (ADR-089). Seven days after it was added, not
before: a word tested the evening it arrived is still in mind, and answering it correctly
demonstrates nothing about retention — which is the only thing this measures. So a
learner's first week has no challenge in it, and the hub card waits in plain sight with
the day on it rather than disappearing.

A word **leaves** the pool once the learner has recalled it — right on the first
attempt — and not merely by being asked (ADR-099). Being asked used to be enough, which
meant the one word somebody had just proved they did not remember was the one word the
challenge never mentioned again. A word that was missed ripens again a week after the
challenge that missed it, and comes back. A word rescued on the retry counts as missed:
that is already the standard the weekly score is computed to. Words that were never
asked **carry over**: somebody who skipped last week finds last week's words beside
this week's, because the words worth asking about are exactly the ones belonging to the
week they were too busy. One sitting is capped at **fifty**; the rest stay ripe, the card
says how many are behind this group, and the next day's reminder offers them again.

**Progress is a bar and not a position** (ADR-091). "3 of 50" is honest and
discouraging — it tells somebody who has just started that they have forty-seven to go,
at the moment they are deciding whether to continue. The bar is front-loaded: the first
five words are worth its opening third, and it still arrives exactly full at the last
question, because the one lie a learner catches instantly is a bar that finishes early.

**It changes nothing.** No word passes or fails, no level moves, no schedule shifts. It
exists to measure retention *after* the pipeline has done its work (R9) — and the curve
above bends the width of a rectangle, never the score.

---

## 8b. The Daily Mission

The card at the top of the hub opens one screen with the learner's whole day (ADR-145).
It shows how much is done, suggests what to start, and lets them start anything else on it.
What kind of day it is, in order:

1. **Friday, with words added this week** — the week's film, then questions about its story
   and about every word of the week. No duties are listed.
2. **Something is due** — one card per skill, with its words, up to one sitting each. The
   suggestion is the exercise left open, or the first skill in the pipeline.
3. **Nothing is due, and some words were hard** — up to ten of them, gone over as multiple
   choice, inside a story, or inside something to listen to. The same words whichever is
   chosen. A word shown is not chosen again for seven days.
4. **None of that** — the free Reading and Listening lessons, with a line saying why.

The learner never marks anything as done. Finishing a lesson anywhere in the app moves the
mission. The same mission waits all day, across restarts, and a finished part is never taken
back. **Nothing on this screen outside an official exercise changes a word** — not its state,
its schedule, its skills, its level or its exposure.

The numbers, the rest day, the three ways and the film are settings in the admin site
(المهمة اليومية → الإعدادات), changed by the Owner without a deploy.

---

## 8c. My progress

The third tab, **تقدمي** (ADR-148). One page that answers: how much have I learned, what is
left, and am I steady at it. Everything on it is worked out by the server.

- **My vocabulary** — words added, in progress, Active, and ready to practise now.
- **This week** — the streak, the weekly goal (four days unless the learner chooses), what was
  finished each day, and this week against the same part of last week.
- **The five skills** — for each, how many of the words *whose turn has come* are done. Tapping
  one shows its rates, each with a sentence saying what it means. Speaking is judged as one
  conversation, so it has a success rate and no accuracy.
- **The word journey** — New word, Meaning chosen, the five skills, Active. A stage opens the
  words at it, and a word opens its own five skills.
- **Over the weeks** — accuracy, words that became Active, learning days, and success in one
  skill at a time.
- **رحلتي** — a card that opens the learner's rewards (8d).

**A learning day** is a day on which something was finished: an exercise, a review, a practice
or the week's film. Opening the app is not one, and neither is leaving an exercise half-way.
Practice counts because the two-day gaps can leave a learner with nothing due.

**It never claims more than it knows.** A rate from a handful of answers is not shown, a chart
waits for two weeks with figures, and a rise or fall is stated only when both weeks can be
compared. Otherwise the page says why not.

## 8d. My WordOS Journey

**رحلتي في WordOS** (ADR-151), opened from a card on the hub and on تقدمي.

- **The avatar** — a falcon that starts in its egg and ends crowned: Beginner, Developing,
  Advanced, Expert, Vocabulary Master. Each stage asks for passed skills and learning days,
  and the later ones for Active words.
- **The shield** — Bronze, Silver, Gold, Platinum. Each asks for several things at once, and
  the page shows every one with how far the learner is.
- **XP** — for a word passing a skill or becoming Active, a finished mission, weekly review
  or film, a consistent week, and for reaching an achievement, shield or stage. Never for
  opening the app, and never twice for the same thing.
- **Achievements** — word collection, active vocabulary, the five skills, consistency and
  special ones. Locked ones show how far along they are.
- **What is next** — one sentence, such as *"3 more Active words to unlock your Silver
  Shield"*, and the next few after it.

**Celebrations** appear on the main tabs and never over a lesson. Points alone pass by at
the top of the screen. A badge, shield or new stage opens a window.

Rewards read the learning and never change it. Nothing earned is taken back. The team
switches, prices and adds rewards in the admin site, under **المكافآت والإنجازات**.

---

## 9. My Words

One searchable, paginated list. Pipeline state is deliberately not a set of tabs: the
learner sees their vocabulary, not the machinery. Search runs server-side over the word
and its meaning, so `بحث` and `research` find the same row. Each word opens on its own
history: which skills it has passed, when it is next due, every attempt and event.

Every entry says **what kind of word it is** — noun, verb, adjective, adverb, and the
closed classes down to *فعل مساعد* and *فعل ناقص* — and, when the entry is an inflection
rather than the plain word, **which form**: *فعل · الماضي* for `went`, *فعل · اسم
المفعول* for `played` (ADR-056). Both are said in the learner's language, never as the
lexicon's own codes. A plain word carries no form label, because nobody needs telling
that `book` is `book`.

This exists because a list can hold `go`, `went`, `gone` and `going` at once (ADR-045),
and `book` the noun beside `book` the verb (ADR-046) — four rows and two rows that the
spelling alone cannot tell apart.

### Changing what a word means (ADR-101)

From the word's own screen, at any point in its journey. **The meaning may change; the
word may not** — and nothing about the journey moves with it: same state, same skill,
same schedule, same attempts. A learner who decides `create` is better written `يصنع`
than `أنشأ` keeps every day of progress on it.

The limit is enforced by the dictionary, because the dictionary is the only thing that
can *name* the word a meaning belongs to. Typing `يحجز` on `create` is not an error
message — it is "that is what `book` means; shall I swap them?", and accepting removes
`create` and starts `book` from Reading, having been tested on nothing. A wording the
dictionary has never seen goes to the checker instead, whose softer objection the learner
may overrule exactly as they may when writing a meaning on the way in (ADR-074).

---

## 10. Settings

| Setting | Owned by | Notes |
|---|---|---|
| Interface language (Arabic default) | the device | ADR-010 |
| Theme (system/light/dark) | the device | ADR-010 |
| Per-skill level | the server | user-selected, shown apart from the validated level |
| Per-skill daily target (5–15) | the server | |
| Interests | the server | editable at any time |
| Daily reminders on/off | the device | ADR-076 — the alarms are this phone's, and so is the OS permission |
| Sign out | — | in the toolbar, one tap, with a confirmation |

### Daily reminders (ADR-076, ADR-090)

Two a day, morning and evening. They are
**local notifications** — no Firebase, no push, no device token — so the phone fires them
offline with the app closed.

That is what shapes the design. There is nobody to ask what a notification should say at
the moment it goes off, so the *server* decides in advance: a week of them, one per slot
per day, each carrying the count that will be true at that moment. A word waiting out a
spaced gap is "nothing due yet" on Tuesday and "1 word is ready" on Thursday, and both
are settled before either is scheduled. The phone translates them into the learner's
language and hands them to the OS; it counts nothing (rule R1).

**Twenty lines, not three** (ADR-090). A notification is the whole decision about whether
the app is opened today, and the same sentence twice a day for a fortnight stops being
read — before it stops being noticed, which is worse. Each line is gated on a fact the
server holds: a streak only goes to somebody who has one, a level that rose only to
somebody whose level rose, a welcome back only to somebody who has been away. None of
them scolds, none of them names the backlog, and most of them carry no number at all.

**A line may only rest on a fact that will still be true when it fires.** These are
scheduled up to a week ahead and cannot be corrected, so anything that looks backwards —
a streak, yesterday, a recent promotion — is restricted to *today's* slots, and the days
beyond are filled from what the schedule itself projects. A learner told they are on a
five-day streak on their third day away has learned that the app does not know them.

Two messages are never rotated away, because their whole value is the moment they arrive:
the day the weekly challenge opens, and the evening a run of days is about to end. The
challenge is announced twice at most — when it opens, and the next day if more than one
sitting is waiting — never daily.

Times are the learner's own wall clock. The plan is refetched on every app open and
resume, and each refresh replaces what is pending rather than adding to it. Signing out
cancels everything: a pending "you have 4 words ready" for an account nobody is signed
into is a notification about somebody else's vocabulary.

### Which language the app uses (ADR-035)

The line falls at what the text **is**, not where it came from:

| Follows the app language | Stays English |
|---|---|
| Instructions ("Write the word") | The passage and the audio |
| Evaluation feedback | Comprehension questions and their options |
| Error messages | The spoken conversation |
| Every label, button and result | The whole placement test |

Fixed instructions travel as a **key**, not a sentence, so the client says them in the
learner's language; generated questions carry no key and are shown exactly as they
arrived. The client sends `Accept-Language`, and the API asks the AI for its feedback in
that language — with English words quoted in English inside Arabic feedback rather than
transliterated. Failures are localised by their stable error code, falling back to the
server's sentence for anything newer than the app.

---

## 11. AI behaviour

| Call | Model | What it returns | Who decides |
|---|---|---|---|
| Passage generation | `gemini-flash-lite` | text, sentences, 5 questions, contexts, glossary, target spans | — |
| Re-telling at another level | same | the same story in new language | — |
| Writing evaluation | same | observations + feedback in the learner's language | the domain |
| Speaking turn | same | the tutor's next reply | — |
| Speaking evaluation | same | per-word observations + feedback | the domain |
| Placement (Speaking/Writing) | same | a CEFR estimate for produced language | the placement engine |

Every response is JSON-schema-constrained. Every call records its prompt version, model
and token count, so a change in behaviour is attributable. **No prompt is ever asked for
a verdict** — there is no `passed` field anywhere for a prompt tweak to start filling in
(R2, ADR-015).

**When the AI is unavailable**, content falls back to stored material and the session is
marked as having used a fallback; a re-telling is refused outright rather than replacing
the passage the learner asked to improve with something worse.

**Active vocabulary reuse.** Up to three Active words, least-exposed first, are offered
to the generator each session. Exposure is then *derived by the server* from the text it
received — never reported by a client (ADR-018) — and it only ever orders the queue
(R8).

---

## 12. The Owner dashboard

Reachable only by an Owner account, and refused by the API for everyone else.

* **Overview** — learners, active today/this week, words added, averages, pipeline
  completion, per-skill pass rates, level distributions, top interests, AI fallback
  rate. All of it scoped by a reporting window: all time, today, 5 days, 10 days, or a
  hand-typed number of days (clamped to ten years, on both sides of the wire).
* **Learners** — searchable, paginated, filtered by the same window, where "active"
  comes from the activity log and not from a `LastLoginAt` column that can only record
  one moment (ADR-025).
* **One learner** — their journey, their mistakes, their daily activity, their
  vocabulary by pipeline state, and the placement evidence behind each level with
  initial-versus-current bands.
* **One word** — its entire history from the event log.
**What the numbers mean** (ADR-052). Every figure here is about *learners*: an Owner
trying the product is excluded from all of them, because the denominators count
learners and mixing the two reported a developer's afternoon as how the audience is
doing. The learner list is the one exception, and says so — it counts **accounts**,
since it contains the Owner's own.

Units are stated rather than implied. A per-skill line reads *"24 sessions · words: 11
passed, 4 failed"*: sessions are sessions, the other two are attempts on words, and the
three never sum because one session covers several words. First-attempt accuracy is
measured over **words the skill has decided** — not over attempts, which every retry
inflates while the numerator cannot move.

"Today" is the learner's day, at a configured product-wide offset (default +3), not
the server's and not UTC: under a UTC boundary every morning before 3am belonged to
yesterday, and a learner who had added six words was told they had added none.

The session-length tile reports the **typical** session rather than the mean. A session
is resumable by design (ADR-039), so one finished the next morning is a duration in
hours — measured: median 16 seconds, mean 45 minutes, longest 46 hours.

* **Feedback** — what learners have written, unhandled first (ADR-053). Each message
  shows their words unedited, who wrote them, their email and phone, and the build it
  was sent from. Marking one handled is reversible, and handled messages fade rather
  than vanish — a list that empties as it is read gives no way back to one marked by
  mistake. Learners write and can never read: no call anywhere returns feedback to a
  learner, their own included.
* **Contact** — on each learner's page, their email and phone, tap to copy. Owner-only,
  and there because the next thing after reading a report is reaching the person who
  sent it.
* **Skip 2 days** — brings that learner's waiting skills forward so the spaced
  gaps can be tested without waiting a week (ADR-037). It moves scheduled dates
  only, never anything that already happened, and the skip is written to the
  activity log so a pipeline finished in an afternoon cannot be mistaken for an
  extraordinary learner. Owner-only, and refused for an ordinary learner even on
  their own schedule.

---

## 12b. Reaching a person

Registration requires a **phone number** (ADR-054) — feedback is only as useful as the
Owner's ability to answer it, and a bug report from someone nobody can reach is a
problem that cannot be followed up. The rule applies to creating an account, never to
having one: accounts made before it continue to work untouched.

Settings carries **Message the team**: one field, one button, and a confirmation that
it arrived. It exists because there was previously no way for a learner to report
anything at all, and a learner who hits a bug and can tell nobody simply stops — which
is the one failure this experiment cannot afford, because it leaves no measurement
behind (ADR-053).

Beside it sits **Contact support**, which opens WhatsApp on the developer's number in
one tap — no dialog, no form (ADR-055). The two are deliberately different things: the
message box is for something that can wait and be read later, the button is for a
learner who is stuck now. If WhatsApp cannot be opened, the number is shown so they can
copy it.

The message is stored as written and shown to the Owner as text. It is never
interpreted — no markup, no links, no HTML anywhere on the path — bounded at 4 000
characters at both ends, and stripped of the control characters PostgreSQL refuses.
The build and platform travel with it so a crash report arrives with a version
attached. The activity log records *that* they wrote, never what they wrote.

---

## 13. Data and privacy

* Passwords: Argon2id. Never logged, never returned, never stored in plain text.
* Tokens: short-lived JWT access + rotating refresh with reuse detection.
* Authorization: every learner-owned row is queried by the caller's own id; another
  learner's id returns 404, not 403, so the id itself reveals nothing.
* Secrets: user-secrets in development, real secret management in production. Nothing
  sensitive is in the client, in the repository or in a log.
* The lexicon is reference data. It is never written from a client request.

Full threat model and the tests that pin it: [`07-SECURITY.md`](07-SECURITY.md).

---

## 14. Robustness

The application is tested against the way people actually use it, not only the happy
path (ADR-036). Specifically pinned:

* Every reporting window a keyboard can produce — including the value that used to
  overflow the server's date arithmetic and empty the dashboard.
* Every kind of rubbish in a search box: wildcards, quotes, script tags, emoji, control
  characters, a pasted NUL byte, 5,000 characters.
* Paging walked off both ends.
* The same answer submitted twice; a session abandoned twice; a skill opened six times
  in the time one session takes to load.
* Leaving a screen while it is still loading, and leaving a listening session with the
  clip still playing.
* Switching language and theme repeatedly with the app already built behind them.
* Signing out from inside a session.

An unreadable query value is a **400**, never a 500. The server log ending a hostile
sweep with zero unhandled exceptions is itself the acceptance criterion.

---

## 15. Verification

| Layer | Count | What it covers |
|---|---|---|
| `WordOs.Domain.Tests` | 94 | the pipeline, the level engine, placement mathematics |
| `WordOs.Api.Tests` | 209 | every endpoint against a real PostgreSQL, plus security and hostile input |
| `mobile/test` | 260 | models, the mock engine's rules, every screen, localisation, stress |
| `mobile/integration_test` | 12 journeys | the real UI against the real stack on a simulator |

The integration journeys are the only tests that can prove the wire contract, the
models and the screens agree with each other, because nothing in them is stubbed:
Flutter → ASP.NET Core → Python → Gemini → PostgreSQL and back.

## Weekly reports (ADR-149)

The calendar in Progress opens closed weeks, newest first. The hub offers the newest
unread week directly. The report shows seven local days, the learner's goal, vocabulary
growth, activity, daily missions, five skill breakdowns, review and comparisons.
Changing language keeps the saved figures. The report never advances a word, starts a
review, changes the reinforcement queue or requires a film.
