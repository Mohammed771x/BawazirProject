# WordOS — Data Model (MVP)

Target store: **PostgreSQL**. Naming below is logical; EF Core entities in Phase 5 use the same
names. The Dart models in `mobile/lib/core/models/` mirror the API projection of these entities.

---

## Enumerations

```
CefrLevel      : A1, A1_PLUS, A2, A2_PLUS, B1, B1_PLUS, B2, B2_PLUS, C1, C1_PLUS, C2
SkillType      : READING, LISTENING, SPEAKING, WRITING, SPELLING
SkillStatus    : PENDING, AVAILABLE, PASSED, FAILED
WordState      : LEARNING, MATURE, ACTIVE, ARCHIVED, DELETED
MeaningSource  : LEXICON, LEARNER, PASSAGE
MeaningCheck   : APPROVED, OVERRIDDEN   (null unless MeaningSource = LEARNER)
LevelChangeType: PLACEMENT, USER_MANUAL_CHANGE, SYSTEM_VALIDATED_CHANGE
SessionKind    : READING, LISTENING, SPEAKING, WRITING, SPELLING, WEEKLY_REVIEW, PLACEMENT
```

`DELETED` is the learner removing a word, never the system (ADR-071). A global query filter keeps
it out of every learner-facing read; the Owner's analytics opt back in. Rule R8 is untouched by it:
R8 forbids *the system* retiring a word, and this is the learner's own list.

`MeaningSource` records where the Arabic meaning came from — the curated lexicon, the learner's own
typing (ADR-072), or the passage that taught the word (ADR-073). Recorded because the three are not
equally trustworthy and the experiment has to be able to tell them apart; never shown to a learner.

`WordState` is the coarse lifecycle. Fine-grained progress lives in the five `word_skill_state`
rows — the doc-level states such as `READING_PENDING` are a *projection* of
(`word.state`, `word.current_skill`, `word_skill_state.status`), never a separate stored field.

---

## Core tables

### `users`
`id`, `email` (unique), `password_hash`, `display_name`, `role` (`USER` | `OWNER` | `ANALYST`),
`onboarding_stage` (`INTERESTS` | `PLACEMENT` | `COMPLETE`), `created_at`, `last_login_at`,
`timezone`, `WeeklyGoalDays` (nullable, 1–7: learning days a week the learner chose; null means
the configured default — ADR-148).

### `user_skill_levels` — one row per (user, skill)
`user_id`, `skill`, `user_selected_level` (**nullable**), `system_assessed_level`
(**nullable**), `confidence` (0–1), `evaluation_sessions_count`, `rolling_accuracy`,
`daily_target_words` (5–15), `spelling_support_mode` (nullable), `updated_at`.

> R6: `system_assessed_level` drives archiving and progression; `user_selected_level` drives
> only the difficulty of generated content.
>
> Both level columns are **NULL for `SPELLING`** — it is measured but carries no CEFR band
> (ADR-008). Its row holds `rolling_accuracy` and `spelling_support_mode`
> (`LETTER_TILES` | `FREE_TYPING`) instead. Spelling *content* difficulty is derived from the
> learner's Reading level.

### `user_interests`
`user_id`, `interest` (slug or free text), `is_custom`, `created_at`.

### `lexicon_entries` — the vocabulary source (ADR-012)

Global, not per-user. Built offline by joining three sources on the WordNet
synset id, then loaded into PostgreSQL and served through our own API:

`sense_id` (PK, WordNet synset id), `text`, `text_normalized`, `lemma`, `part_of_speech`,
`definition_en` (Open English WordNet), `meaning_ar` (Arabic WordNet),
`meaning_ar_normalized`, `cefr_level` (CEFR-J / Octanove, nullable), `frequency_rank`,
`source_flags`, `updated_at`.

Two provenances live here, and a row declares which it is in `source_flags`:

* **Joined** from the three datasets — 175,611 rows, `en=oewn;ar=awn;cefr=…`.
* **Authored** — the 167 closed-class words WordNet does not carry (pronouns, articles,
  auxiliaries, modals, prepositions, conjunctions, question words), written into the importer
  because those classes are finite and no upstream dataset supplies them (ADR-033). They carry
  `en=wordos-closed-class`, a part of speech WordNet does not use (`pron`, `det`, `aux`,
  `modal`, `prep`, `conj`, `part`, `intj`), and `frequency_rank = -1` so the auxiliary `are`
  outranks the unit of area that shares its spelling.

`meaning_ar_normalized` is the searchable fold of the Arabic gloss — diacritics and tatweel
stripped, the alef and ya families collapsed, ta marbuta written as ha — with a trigram index,
so a learner can find an English word by typing what it means (ADR-034). The displayed gloss is
never changed.

```
English word ─┐
              ├─ synset (sense_id) ─┬─ definition_en   (Open English WordNet)
part of speech┘                     ├─ meaning_ar      (Arabic WordNet)
                                    └─ cefr_level      (CEFR-J / Octanove)
```

Indexes: `text text_pattern_ops` for prefix autocomplete (`bo` → `book`),
`(text, part_of_speech)`, and a trigram index on `text` for spelling
suggestions.

> **`sense_id` is the identity.** `book` alone is not: `book = كتاب` and
> `book = يحجز` are different synsets and therefore different vocabulary items.
> `source_flags` records which source supplied each field, so an entry whose
> Arabic gloss came from the machine-translated portion of Arabic WordNet stays
> auditable and replaceable.
>
> Rows are never written from a client request. `POST /words` treats the body as
> a **lookup key** and copies the stored row.

### `words` — one row per (user, word, intended meaning)
`id`, `user_id`, `sense_id` (→ `lexicon_entries`), `text`, `meaning` (Arabic, user-chosen
sense), `meaning_source`, `definition_en`, `part_of_speech`, `cefr_level`, `state`,
`meaning_check`, `current_skill`, `added_at`, `matured_at`, `activated_at`, `archived_at`, `deleted_at`,
`exposure_count`, `last_reviewed_at`, `next_eligible_at`, `updated_at`.

`sense_id` joins to `lexicon_entries` only when `meaning_source` is `LEXICON`.

`definition_en`, `part_of_speech` and `cefr_level` normally come from `lexicon_entries` — including
for a learner-written meaning, because they decide which passages the word appears in and how
Spelling clues it, and are not the learner's to invent. For a word the lexicon does not hold at all
they come from the AI checker instead (ADR-075), filtered first: a part of speech outside the set
this app can label is stored empty, and a band off the CEFR ladder falls back to `B1`. Those rows are
identifiable — `meaning_source = LEARNER` with a `custom:` sense id — so a later audit can find every
one of them.

`meaning_check` records what the AI checker made of a learner-written meaning (ADR-074) — and, when
it is `OVERRIDDEN`, that the learner saved it over the checker's objection. Null for the two sources
that are not checked. Kept because "the model said no and the learner said yes" is what explains a
word failing a fortnight later.

A learner-written or passage-taken meaning has no synset to point at, so it carries a **derived** id —
`custom:` + the first 128 bits of `SHA-256(text|meaning)` — which is what keeps the unique index on
`(user_id, sense_id)` doing its job for those too (ADR-072).

That index is filtered on `state <> 'DELETED'`: a learner who removes a word and adds it back gets a
genuinely new row, starting at Reading with no history (ADR-071).

Unique constraint: `(user_id, sense_id)` — that is the duplicate rule in the
schema rather than only in code.

*A word is only meaningful together with its intended meaning — `book = كتاب` and `book = يحجز`
are two independent rows with independent journeys.*

### `word_skill_states` — exactly five rows per word
`word_id`, `skill`, `status`, `available_at` (nullable), `attempts`, `passed_at`, `failed_at`,
`last_attempt_at`.

Eligibility for a session = `state = LEARNING` **and** `skill = word.current_skill` **and**
`status ∈ {AVAILABLE, FAILED}` **and** `available_at ≤ now`.

### `word_exposures` — why `words.exposure_count` cannot drift
`id`, `word_id`, `source` (`AI_CONTENT_REUSE`, `WEEKLY_REVIEW`), `source_id` (the session or
review that caused it), `occurred_at`.

Unique: `(word_id, source, source_id)`. Every increment of `exposure_count` writes exactly one
row here, so one generating event credits a word **once** however many times it appears in the
content or across the turns of a conversation. A later session is a new encounter and counts
again. No endpoint accepts an exposure value; the server derives it by reading content it
generated itself (ADR-018, rule R8).

### `word_events` — append-only word history
`id`, `word_id`, `type` (`ADDED`, `SKILL_STARTED`, `SKILL_PASSED`, `SKILL_FAILED`,
`BECAME_MATURE`, `ENTERED_ACTIVE`, `EXPOSURE_INCREMENTED`, `ARCHIVED`, `DELETED`), `skill`,
`payload` (jsonb), `created_at`.

Survives the word being deleted, which is the point of deleting by state: the journey a learner gave
up on is still readable, and *where* they gave up is `words.current_skill` (ADR-071).

---

## Session tables

### `sessions`
`id`, `user_id`, `kind`, `skill_level_used`, `started_at`, `completed_at`, `word_count`,
`passed_count`, `failed_count`, `duration_ms`, `ai_content_id`.

### `session_items` — one per question / task
`id`, `session_id`, `word_id` (nullable for comprehension items), `item_type`
(`COMPREHENSION`, `TARGET_WORD`, `WRITING_TASK`, `SPEAKING_TURN`, `SPELLING_TASK`,
`REVIEW_ITEM`), `prompt`, `prompt_key` (nullable), `options` (jsonb, **already shuffled by the
backend**), `correct_answer`, `user_answer`, `is_correct`, `attempt_number`, `answered_at`,
`time_ms`.

Spelling tasks carry three more: `clue` and `clue_kind` (the first rung of the hint ladder) and
`hints` (jsonb — the whole ladder, easiest last, ADR-032), plus `letters` and `input_mode` for
the tile pool. Listening items carry `audio_text`; Reading target words carry `context`.

`prompt_key` is what makes an instruction sayable in the learner's language: it is set for the
fixed instructions (`WRITE_THE_WORD`, `WRITE_A_SENTENCE`, `WRITE_A_SENTENCE_ABOUT_YOURSELF`) and
**null for anything written for this session in particular**, because a comprehension question
is content and content is not translated (ADR-035). `prompt` still carries the English text
either way, as the fallback for a client that does not know a key.

### `ai_contents`
`id`, `session_id`, `skill`, `prompt_version`, `model`, `request` (jsonb), `response` (jsonb),
`latency_ms`, `tokens`, `parse_ok`, `created_at`. Historical rows are never mutated — that is
how prompt versions are compared later.

### `ai_evaluations`
`id`, `session_item_id`, `word_id`, `used_word`, `meaning_correct`, `usage_correct`,
`understandable`, `pronunciation_acceptable`, `grammar_note`, `result` (`PASS`/`FAIL`),
`feedback`, `raw` (jsonb), `created_at`.

*The backend reads these fields and applies its own rule to set skill status — it never takes an
AI "passed" verdict as the state change itself (R2).*

---

## Review, levels, configuration, analytics

### `weekly_reviews`
`id`, `user_id`, `period_start`, `period_end`, `total_words`, `first_pass_correct`,
`weekly_score`, `completed_at`.

### `weekly_review_items`
`review_id`, `word_id`, `attempt_number`, `is_correct`, `answered_at`.
Wrong answers re-enter the queue; only `attempt_number = 1` feeds `weekly_score` (R9).

`weekly_reviews.Purpose` (`Weekly`, `Practice`, `Reinforcement`, `Film`) and
`DailyMissionId` say what a run is for; everything but `Weekly` is also `IsPractice`.
`weekly_review_items.Kind` and `Context` describe the question, and `WordId` is null for a
question about a film's story (ADR-145, ADR-146).

### The Daily Mission (ADR-145, ADR-146)

| Table | One row per | Holds |
|---|---|---|
| `daily_missions` | learner per local day (unique) | type, status, totals, percentage, chosen mode, film, week |
| `daily_mission_items` | thing in it | word, skill (duties only), type, priority score, status. Unique on (mission, type, word, skill), nulls equal |
| `supplemental_review_sessions` | multiple-choice round | `ReviewId` → the weekly-review run that asked, counts, accuracy, status |
| `supplemental_review_items` | answer in one | word, its state then, answer, right or wrong, attempt number |
| `word_reinforcement_history` | word per experience per mission | when shown, answered and finished; review count; `CooldownUntil` |
| `weekly_films` | learner per learning week (unique) | words, those used, screenplay, questions, voices (`AudioPack`, dropped after the week) |
| `product_settings` | settings document | JSON the Owner saved, over the deployed values |

`skill_sessions.DailyMissionId` marks a practice passage made for a mission.

### Rewards (ADR-151)

| Table | One row per | Holds |
|---|---|---|
| `achievement_definitions` | achievement (`Key`) | category, metric, threshold, words in both languages, XP, active, order, optional dates. 27 seeded; the admin adds and edits, never deletes |
| `user_achievements` | learner and achievement (unique) | when it was earned, when it was credited |
| `xp_transactions` | piece of evidence paid for (unique on user + `SourceKey`) | reason, points, points before a campaign, campaign, when it happened |
| `reward_steps` | learner, track and rank (unique) | each shield and avatar stage reached |
| `reward_profiles` | learner | total XP, shield and stage now, and up to when celebrations were shown |

The switches, XP values, shields, stages and campaigns are the `rewards` document in
`product_settings`. Everything cascades with the account.

### Notifications (ADR-147)

| Table | One row per | Holds |
|---|---|---|
| `user_notification_preferences` | learner | on/off, preferred time, timezone, quiet hours, a switch per kind, and the phone's own permission as last reported |
| `notification_campaigns` | way of saying one situation in one language | name, type, situation, title and body templates, deep link, active |
| `notification_logs` | notification given to a phone | text as sent, type, word, skill, mission, `DutyKey`, status, and when it was scheduled, sent, delivered and opened |
| `notification_events` | thing that happened to one | `Scheduled`, `Sent`, `Delivered`, `Opened`, `Failed`, `Cancelled`, `PracticeStarted`, `PracticeCompleted`; `SubjectId` is the session, review or film |

`ix_notification_logs_one_per_duty` allows one live row per learner and `DutyKey`. Rows
taken back are deleted after a day. `skill_sessions.NotificationId` and
`weekly_reviews.NotificationId` say which notification led there;
`skill_sessions.ResumedAt` is when an unfinished exercise was last picked up again.

### `level_changes`
`id`, `user_id`, `skill`, `previous_level`, `new_level`, `change_type`, `reason`,
`sessions_considered`, `accuracy`, `created_at`.

Written on **every** level movement, manual or system-validated. Only
`SYSTEM_VALIDATED_CHANGE` may drive archiving (R6); a manual change is recorded
and otherwise inert. See ADR-013 for the promotion, demotion and archiving
policy, and `mobile/test/level_progression_test.dart` for the pinned rules.

### `configurations`
`key`, `value` (jsonb), `scope` (`GLOBAL` | `USER`), `user_id` (nullable), `updated_at`,
`updated_by`. Seeded with the defaults in `00-PROJECT-PLAN.md` §5 (R3).

### `analytics_events` — the event log (ADR-125, ADR-143, ADR-150)
`id`, `event_id` (uuid, **unique**), `user_id`, `name` (closed list), `source` (`CLIENT` | `SERVER`),
`occurred_at`, `received_at`, `app_session_id`, `session_id`, `word_id`, `skill`, `attempt`, `result`,
`duration_ms`, `content_level`, `screen`, `app_version`, `platform`, `props` (jsonb, flat scalars, ≤ 2 KB).

Append-only. Every name, its meaning and what it must carry: [`11-EVENT-DICTIONARY.md`](11-EVENT-DICTIONARY.md).
`app_session_id` is a visit to the app; `session_id` is an exercise or weekly review.

Learning outcomes (`word_added`, `skill_passed`, `word_activated` …) are written here in the same
transaction as the change. `words`, `word_events`, `skill_sessions` and `weekly_reviews` remain the source
of truth for them, and `GET /admin/intel/validation` compares the two. Rows with `props.backfilled` were
written from those tables by the `StandardAnalyticsEvents` migration.

Skill difficulty uses the existing columns and JSON properties. The exercise ID is
`session_id`. An item ID, exercise type, template and evaluator attribution live in
`props`. A comprehension question or conversation turn has no single `word_id`.
The evaluator's per-word decisions for Speaking each carry one. The admin API
derives aggregates on demand. This feature requires no schema change.

Indexes: `event_id` (unique), `(user_id, occurred_at)`, `(name, occurred_at)`, `session_id`.

### `admin_notes`, `admin_inquiries`, `admin_audit_events` (ADR-125)
Internal notes on feedback (never shown to learners); saved investigations with their full
result as shown (`result_json`); and who in the admin area opened or changed what
(`actor_id`, `action`, `target_id`, `client_address`). Authors are `RESTRICT`, not cascaded:
removing an admin must not erase what they wrote.

`feedback_messages` gains a nullable `category` (READING … ADD_WORD, OTHER), chosen by the
learner.

---

## Relationship overview

```
users ─┬─ user_skill_levels (5)
       ├─ user_interests (n)
       ├─ words (n) ─┬─ word_skill_states (5)
       │             └─ word_events (n)
       ├─ sessions (n) ─┬─ session_items (n) ── ai_evaluations (0..1)
       │                └─ ai_contents (0..1)
       ├─ weekly_reviews (n) ── weekly_review_items (n)
       ├─ level_changes (n)
       └─ analytics_events (n)
```

## Invariants

1. Every `words` row has exactly five `word_skill_states`.
2. `word.state = ACTIVE` ⟺ all five statuses are `PASSED` (and `current_skill IS NULL`).
3. A `PASSED` skill status is never reverted by a failure in another skill (R5).
4. `next_eligible_at = passed_at + skill_interval_days` at each transition (R3 value).
5. Words are never deleted; archiving is a state change only (R8 / lifecycle §31).
7. A word may be archived only from `ACTIVE`, only when the **system-validated**
   level exceeds the word's level by `archive_level_gap_steps`, and only when
   `exposure_count >= archive_min_exposure` (ADR-013).
6. Weekly review writes only to `weekly_review*` and `analytics_events` (R9).
8. The Daily Mission writes to its own tables, `weekly_review*` and practice
   `skill_sessions`, and to no row the pipeline, the level engine or archiving reads
   (ADR-145).

9. Rewards read the learning tables and write only to their own five and to
   `analytics_events`. No word, skill state or due date is reachable from them (ADR-151).

## Weekly reports (ADR-149)

Migration `20261221155947_WeeklyReports` follows `StudentWeeklyGoal`.
`weekly_reports` has an application-generated UUID, cascading user FK, unique
`(user_id, week_start)` and a week_end index. Local dates are inclusive.
`report_data_json` is a versioned JSONB snapshot. The summary columns mirror it,
with duration in milliseconds and rates in [0,1]. The unused film column stays null.
Only `viewed_at` and `viewed_session_id` accept a first-view update. The runtime
grant is in `backend/migrate-neon.sh`. Existing user timezone storage holds the
phone's IANA name or a validated offset. Legacy UTC is an unset value. Explicit
UTC uses Etc/UTC.
