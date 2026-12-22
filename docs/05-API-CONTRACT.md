# WordOS — REST API Contract (v1)

> **Implementation status (2026-08-16).** Every section below is implemented in
> the ASP.NET Core backend against real PostgreSQL, and the Flutter client is
> wired to all of it — verified by an integration test that drives the real UI
> against the running stack (`mobile/integration_test/`).
>
> | Area | Status |
> |---|---|
> | Auth (`register`/`login`/`refresh`/`logout`), `/me` | ✅ |
> | Onboarding: interests catalogue, `PUT /me/interests` | ✅ |
> | Placement: `start` / `answer` / `complete` (adaptive) | ✅ |
> | Skills Hub `GET /hub` | ✅ |
> | Words: `lookup` (prefix), `POST /words`, `GET /words` | ✅ |
> | Settings: skill level, daily target, `/config` | ✅ |
> | Admin: `overview` / `users` / `users/{id}` | ✅ |
> | Skill sessions (five skills), resume, abandon | ✅ |
> | Weekly review | ✅ |
> | Exposure from AI content reuse | ✅ (ADR-018) |
>
> All five skills, resume included, are verified through the **real Flutter UI**
> against this backend — see `mobile/integration_test/`.

The single interface between **Flutter** and the **C# backend**. The Flutter `WordOsApi`
abstraction and the Phase-1 mock both implement exactly this; Phase 5 makes it real.

- Base: `/api` · JSON · `Authorization: Bearer <jwt>` on everything except auth endpoints.
- Enum values are the SCREAMING_SNAKE strings from `04-DATA-MODEL.md`.
- Dates are ISO-8601 UTC.
- Errors: `{ "error": { "code": "STRING_CODE", "message": "...", "details": {...} } }` with
  conventional HTTP status codes.
- Rate limits (ADR-137): `429 { "error": { "code": "RATE_LIMITED", "message": "..." } }`, with
  `Retry-After` (seconds) when the limiter knows the wait. Sign-in, forgot and reset are also
  limited per account; `/auth/refresh` has its own per-address budget; a written meaning, a
  passage word and a meaning edit spend a per-learner meaning-check budget.
- Concurrency (ADR-137): `complete`/`abandon` of one session, the redemption of one refresh token,
  and a learner's weekly-review `start`/`complete` are serialised. A duplicate arriving at the
  same moment gets the answer a later duplicate would (`409 SESSION_COMPLETE`,
  `404 SESSION_NOT_FOUND`, the refresh replay path) — never a second application.
- `POST /events`: a `wordId` or `sessionId` belonging to another learner is dropped from the
  event (set to null) rather than stored.

---

## Auth & profile

| Method | Path | Body → Response |
|---|---|---|
| POST | `/auth/register` | `{email, password, displayName, phoneCountryCode, phoneNumber}` → `AuthResponse` — the number is **required** (ADR-054) |
| POST | `/auth/login` | `{email, password}` → `AuthResponse` |
| POST | `/auth/refresh` | `{refreshToken}` → `AuthResponse` (rotates the token) |
| POST | `/auth/logout` | — → `204` |
| POST | `/auth/password/forgot` | `{email}` → **always** `202 {message}` (ADR-078) |
| POST | `/auth/password/reset` | `{email, code, newPassword}` → `200 {message}` |
| GET | `/me` | — → `UserProfile` |
| POST | `/auth/email/verify` | `{code}` → `200 UserProfile` (ADR-141) |
| POST | `/auth/email/resend` | — → `202 {resendAfterSeconds}` · `429` inside the cooldown |
| POST | `/me/delete` | `{password}` → `204` — deletes the account and all its data (ADR-140) |

### Confirming the email address (ADR-141)

Only when `WordOs:RequireEmailVerification` is on (off by default). A new
account's `onboardingStage` is then `VERIFY_EMAIL`, and a six-digit code is
emailed after the account is saved. The client routes on the stage as it does
for `INTERESTS` and `PLACEMENT`.

```jsonc
// POST /auth/email/verify   (signed in)
{ "code": "048213" }

// 200 — the profile, now at INTERESTS. Repeating it once verified answers the
// same, so a retry whose first reply was lost is harmless.
```

| Failure | Code |
|---|---|
| Wrong code | `400 INVALID_EMAIL_CODE` |
| Expired (30 min) or five wrong guesses | `400 EMAIL_CODE_EXPIRED` → send a new one |
| Resend within 60 s of the last code | `429 RATE_LIMITED` + `Retry-After`, `retryAfterSeconds` |
| Resend once verified | `409 EMAIL_ALREADY_VERIFIED` |
| Saving interests or placement before verifying | `409 EMAIL_NOT_VERIFIED` |

A new code replaces the last one and its wrong guesses.

### Deleting the account (ADR-140)

```jsonc
// POST /me/delete   (signed in)
{ "password": "the account's password" }

// 204 — the account and every row of its data are gone: words, sessions,
// placement, levels, interests, reviews, feedback, events, tokens. The client
// drops its tokens; the access token it held now gets 401 from /me.
```

| Failure | Code |
|---|---|
| Wrong password | `400 WRONG_PASSWORD` — not 401, the session is fine |
| Ten wrong tries in 15 minutes | `429 RATE_LIMITED` (the per-account sign-in budget) |
| `OWNER` / `ANALYST` | `403 STAFF_ACCOUNT` |

### Forgotten password

```jsonc
// POST /auth/password/forgot
{ "email": "learner@example.com" }

// 202 — identical for a registered address, an unknown one, and an email
// provider that is down. Anything that differed would turn this into a way to
// ask "does this person have an account here".
{ "message": "If that email is registered, a code is on its way." }
```

A six-digit code is emailed, valid for `PasswordResetCodeExpiryMinutes`
(15). Requesting another retires the previous one.

```jsonc
// POST /auth/password/reset
{ "email": "learner@example.com", "code": "048213",
  "newPassword": "at-least-eight" }

// 200 — and no tokens. The learner signs in afterwards with the password they
// just chose, so an intercepted code alone is not a session.
{ "message": "Password changed. Please sign in." }
```

Every failure is one answer, `400 INVALID_RESET_CODE`: wrong code, expired
code, already-used code, too many wrong guesses, and an email that was never
registered. Distinguishing them would say whether the account exists, or
confirm that a guessed code once did. Five wrong guesses burn the code —
which is what makes six digits defensible against a search space of a million.

Redeeming a code **revokes every refresh token** for that user. A reset exists
to answer "someone else knows my password", and leaving their session alive
would answer it halfway.

```jsonc
// AuthResponse
{ "token": "jwt", "expiresAt": "2026-08-16T10:00:00Z",
  "refreshToken": "opaque", "user": { /* UserProfile */ } }

// The access token is short-lived; the refresh token is long-lived, single-use
// and rotated. Presenting one twice revokes the whole family — a leaked token is
// worth one call. Clients refresh on a 401 and retry once, so an expired access
// token never signs a learner out mid-session.

// UserProfile
{
  "id": "u_1", "email": "a@b.c", "displayName": "Ahmed", "role": "USER",
  "onboardingStage": "COMPLETE",              // INTERESTS | PLACEMENT | COMPLETE
  "interests": ["technology", "football"],
  "skillLevels": [ /* SkillLevel */ ],
  "createdAt": "2026-08-12T09:00:00Z"
}

// SkillLevel  (one per skill — levels are independent)
{
  "skill": "READING",
  "userSelectedLevel": "B1",
  "systemAssessedLevel": "B1",
  "evaluationSessions": 6,
  "rollingAccuracy": 0.82,
  "dailyTargetWords": 10,
  "confidence": 0.78          // placement precision, 0–1
}

// Both level fields are NULL for SPELLING — it is measured but carries no CEFR
// band (ADR-008). Clients branch on the skill, never on a sentinel level.
{
  "skill": "SPELLING",
  "userSelectedLevel": null,
  "systemAssessedLevel": null,
  "evaluationSessions": 3,
  "rollingAccuracy": 0.75,
  "dailyTargetWords": 10,
  "confidence": 1.0
}
```

## Onboarding

| Method | Path | Body → Response |
|---|---|---|
| GET | `/onboarding/interests` | — → `[{slug, labelEn, labelAr, emoji}]` |
| PUT | `/me/interests` | `{interests: ["technology", "قراءة"]}` → `UserProfile` |
| POST | `/placement/start` | — → `PlacementStep` |
| POST | `/placement/{id}/answer` | `{itemId, answer}` → `PlacementStep` |
| POST | `/placement/{id}/complete` | — → `PlacementResult` |

Placement is **adaptive** (ADR-009, [`06-PLACEMENT-ALGORITHM.md`](06-PLACEMENT-ALGORITHM.md)):
the next question depends on how the previous one was answered, so the client is
handed one item at a time instead of a fixed list.

```jsonc
// PlacementStep — `item` is null exactly when `isComplete` is true
{
  "sessionId": "pt_1",
  "isComplete": false,
  "item": {
    "id":"rd_b1_1", "skill":"READING", "type":"MULTIPLE_CHOICE",
    "passage":"…optional…", "audioText":null,          // audioText = TTS stem
    "prompt":"What surprised the library staff?",
    "options":["…","…","…","…"]                       // already shuffled (R7)
  },
  "progress": { "answered": 4, "estimatedTotal": 8,    // exact since ADR-098
                "currentSkill":"READING", "skillCount":4 }
}
// `skillIndex` was listed here and has never been sent — not by this version and
// not by the first. Found by starting a placement on the live service and reading
// what came back (2026-09-28). Harmless: both the current app and every older one
// read it as `?? 0`, and no screen uses it. Recorded rather than silently removed
// so nobody adds a screen that trusts it.


// PlacementResult — levels are computed server-side (ADR-007)
{
  "levels": [ /* SkillLevel — `confidence` is meaningful here */ ],
  "spelling": { "itemsAnswered": 0, "correct": 0,
                "supportMode": "LETTER_TILES" },       // always (ADR-100)
  "summary": "…short human text…"
}
```

> **Eight questions**: three Reading, three Listening, one Speaking, one
> Writing (ADR-098). `estimatedTotal` keeps its name and is now the real total;
> it is still clamped upwards, so a run started under an older, longer version
> of the test cannot report more answered than there are questions.
>
> Spelling is no longer asked about. The `spelling` object stays in the payload
> — it is published contract, and a client that drew a "spelling measured" row
> reads 0 of 0 rather than crashing on a missing object — and `supportMode` is
> the mode every learner now starts on.
>
> Speaking and Writing are one question each, so their `confidence` is near
> zero by construction and the client shows those rows as provisional.

> The item's difficulty band is deliberately **not** in the projection, and the
> correct answer never leaves the server.
>
> Errors: `ITEM_NOT_CURRENT` (409) if the answered item is not the active one —
> a retry after a dropped connection must not corrupt the estimate;
> `PLACEMENT_INCOMPLETE` (409) on completing early; `PLACEMENT_NOT_FOUND` (404)
> for an expired run.

## Skills Hub

| Method | Path | Response |
|---|---|---|
| GET | `/hub` | `HubState` |

```jsonc
{
  "dailyProgress": { "wordsAddedToday": 4, "dailyTarget": 10 },
  "skills": [
    { "skill":"READING", "availability":"AVAILABLE",   // AVAILABLE | EMPTY | LOCKED
      "dueWordCount": 7, "sessionWordCount": 5,        // sessionWordCount = target-capped, and at most 10 up to A2+ (ADR-126)
      "level":"B1", "nextDueAt": null,
      // An unfinished session. This is how a session survives the app being
      // killed: the client stores nothing about sessions (R4), it asks the hub.
      // A skill with one is AVAILABLE even when no new words are due.
      "activeSessionId": "s_9" },
    { "skill":"LISTENING", "availability":"EMPTY", "dueWordCount":0,
      "sessionWordCount":0, "level":"B1", "nextDueAt":"2026-08-14T00:00:00Z",
      "activeSessionId": null }
  ],
  // `nextAvailableAt` is the day the learner's first words ripen and is set
  // whenever `available` is false — the card waits in plain sight with the date
  // on it rather than disappearing for a week (ADR-089).
  // `practiceAvailable` is true once a review is finished and no challenge is
  // open: the card then offers that review's words again as practice rather
  // than locking (ADR-120). `practiceWordCount` is how many.
  "weeklyReview": { "available": true, "wordCount": 23,
                    "wordsWaitingAfterThis": 13,
                    "periodStart":"2026-08-05T00:00:00Z", "nextAvailableAt": null,
                    "practiceAvailable": false, "practiceWordCount": 0 },
  "vocabulary": { "learning": 31, "active": 12, "archived": 0 }
}
```

> The client renders `availability` verbatim. It never computes it (R1).

## My progress (ADR-148)

| Method | Path | Body → Response |
|---|---|---|
| GET | `/progress` | `StudentProgress` |
| PUT | `/progress/goal` | `{days: 1–7}` → `{goalDays}` |

```jsonc
{
  "generatedAt": "…", "today": "2026-12-21",
  // Words the learner still has. added = inProgress + active + archived.
  // awaitingPractice = every hub `dueWordCount` added up. nextReadyAt only when it is 0.
  "vocabulary": { "added":46, "inProgress":38, "active":5, "archived":3, "awaitingPractice":21, "nextReadyAt":null },
  "skills": [                      // in pipeline order
    { "skill":"READING",
      "eligible":46, "completed":32, "pending":14,     // eligible = completed + pending
      "readyNow":3, "opensLater":11,                   // pending = readyNow + opensLater
      "notReached":0, "nextOpensAt":"…",               // notReached is in no denominator
      "questions":39, "answers":54, "wordsJudged":14,
      // Shares 0–1, null when there is nothing to divide by. Speaking's accuracies
      // and retry rate are always null: a conversation has no questions.
      "firstAttemptAccuracy":0.28, "overallAccuracy":0.30, "successRate":0.43, "retryRate":0.21,
      // false: known, and too few to show. The app says so instead of the figure.
      "accuracyReady":true, "successReady":true } ],
  "week": { "from":"2026-12-19", "to":"2026-12-25",    // Saturday to Friday, reporting day
            "learningDays":2, "sessions":2, "practice":0, "skillsCompleted":4,
            "wordsAdded":11, "wordsActivated":0,
            "learningMinutes":null,                    // null: exercises done, time not known
            "days":[{ "date":"2026-12-19", "today":false, "future":false, "learned":true, "sessions":1, "practice":0 }] },
  "totals": { "sessions":11, "learningDays":6, "learningMinutes":65.1 },
  "consistency": { "currentStreak":1, "longestStreak":2, "learnedToday":true, "learningDaysThisWeek":2,
                   "goalDays":4, "goalChosen":false, "goalMet":false },
  // stage: NEW_WORD | MEANING_SELECTED | SKILL | ACTIVE. `here` = words at it now.
  "journey": [{ "stage":"SKILL", "skill":"READING", "passed":32, "here":14 }],
  // verdict: UP | DOWN | SAME | NOT_ENOUGH. With NOT_ENOUGH both figures are null and
  // reason is WEEK_JUST_STARTED | NO_PREVIOUS_WEEK | PREVIOUS_WEEK_QUIET | FEW_ANSWERS.
  "comparison": [{ "metric":"ACCURACY", "current":0.88, "previous":0.80, "verdict":"UP", "reason":null }],
  "trends": { "weeks":[{ "weekStart":"2026-12-19", "current":true, "learningDays":2, "wordsActivated":0,
                         "answers":6, "accuracy":null,
                         "skills":[{ "skill":"READING", "wordsJudged":0, "successRate":null }] }],
              "accuracyReady":true, "countsReady":true, "skillsReady":["READING"] }
}
```

> Metrics are `ACCURACY`, `LEARNING_DAYS`, `SKILLS_COMPLETED`, `WORDS_ACTIVATED`. The app
> draws verdicts and never compares anything itself (R1). Definitions: ADR-148.

## My journey: rewards (ADR-151)

| Method | Path | Body → Response |
|---|---|---|
| GET | `/journey` | `Journey`. Credits whatever is new first, so asking twice gives nothing twice |
| POST | `/journey/seen` | `{asOf}` → 204. The celebration with this `asOf` was shown |

```jsonc
{
  "generatedAt": "…", "enabled": true,          // false: everything below is null or empty
  "totals": { "wordsAdded":46, "activeWords":8, "skillsCompleted":19, "learningDays":5 },
  "week": { "days":0, "needed":4, "daysLeft":4 },
  // xp, avatar, shield and achievements are null when switched off.
  "xp": { "total":1395, "thisWeek":0, "rules":[{ "reason":"SKILL_PASSED", "points":10 }],
          "recent":[{ "reason":"SKILL_PASSED", "name":null, "count":8, "points":80, "day":"2026-09-29", "campaign":null }] },
  "shield": { "current":"BRONZE", "next":"SILVER", "progress":0.576,      // avatar has the same shape
              "ranks":[{ "key":"SILVER", "name":{"ar":"…","en":"…"}, "look":2, "color":"#8E9BAE", "xp":150,
                         "reached":false, "reachedAt":null,
                         "requirements":[{ "metric":"WORDS_ADDED", "value":46, "target":20, "met":true }] }] },
  "achievements": { "unlocked":8, "total":26,
                    "items":[{ "key":"WORDS_50", "category":"WORD_COLLECTION", "title":{}, "description":{},
                               "metric":"WORDS_ADDED", "value":46, "target":50, "xp":60, "unlockedAt":null, "endsOn":null }] },
  // The nearest thing, then the next few. kind: SHIELD | AVATAR | ACHIEVEMENT.
  "nextMilestone": { "kind":"ACHIEVEMENT", "key":"WORDS_50", "name":{}, "description":{}, "look":0, "color":null,
                     "category":"WORD_COLLECTION", "xp":60, "share":0.92,
                     "gaps":[{ "metric":"WORDS_ADDED", "value":46, "target":50, "remaining":4 }] },
  "upcoming": [],
  "campaigns": [{ "key":"WINTER", "name":{}, "multiplier":2, "endsOn":"2026-12-31", "reasons":["SKILL_PASSED"] }],
  // What was credited and not yet shown. first: everything from before the learner met this.
  "celebration": { "asOf":"…", "first":false, "xp":180, "shield":null, "avatar":null, "achievements":[] }
}
```

Metrics: `WORDS_ADDED`, `ACTIVE_WORDS`, `SKILLS_COMPLETED`, `READING_PASSED` … `WRITING_PASSED`,
`LEARNING_DAYS`, `CONSISTENT_WEEKS`, `WEEKLY_CYCLES`, `DAILY_MISSIONS`, `WEEKLY_REVIEWS`,
`FILMS_COMPLETED`, `FIRST_ACTIVE_WITHIN_DAYS`. Categories: `WORD_COLLECTION`,
`ACTIVE_VOCABULARY`, `SKILL_MASTERY`, `CONSISTENCY`, `SPECIAL`. Reasons: `SKILL_PASSED`,
`WORD_ACTIVATED`, `DAILY_MISSION`, `WEEKLY_REVIEW`, `WEEKLY_FILM`, `CONSISTENT_WEEK`, and
`ACHIEVEMENT`, `SHIELD`, `AVATAR`, which are priced where they are defined.

> The app draws the numbers and builds the sentence from `gaps`. It never decides that
> something is earned (R1).

## Daily Mission (ADR-145, ADR-146)

| Method | Path | Body → Response |
|---|---|---|
| GET | `/daily-mission` | — → `DailyMission` (makes today's if there is none; the same one all day) |
| POST | `/daily-mission/reinforcement` | `{mode: MULTIPLE_CHOICE\|READING\|LISTENING}` → `{mode, review: WeeklyReviewSession\|null, session: SkillSession\|null}` |
| POST | `/daily-mission/film` | — → `{status}` (asks for the film, or again after a failure) |
| GET | `/daily-mission/film` | — → `WeeklyFilm` |
| POST | `/daily-mission/film/progress` | `{stage: OPENED\|WATCHED}` → 204 |
| POST | `/daily-mission/film/review` | — → `WeeklyReviewSession` |

Every request may carry `X-WordOS-Utc-Offset` (minutes ahead of UTC). It decides which
calendar day "today" is, and nothing else.

```jsonc
// DailyMission — {"enabled": false} and nothing more when it is switched off
{ "enabled": true, "missionId": "…", "date": "2026-12-19",
  // CORE_SKILL_DUTIES | SUPPLEMENTAL_VOCABULARY_REVIEW | WEEKLY_FILM
  // | FREE_PRACTICE (nothing to make a mission of: missionId is null)
  "kind": "CORE_SKILL_DUTIES",
  "status": "IN_PROGRESS",      // PENDING | IN_PROGRESS | COMPLETED
  "isRestDay": false,
  // null | NO_DUTIES | NO_WEEKLY_WORDS | RECENTLY_REVIEWED | NOTHING_DIFFICULT | NO_WORDS
  "notice": null,
  "progress": { "total": 11, "completed": 7, "remaining": 4, "percentage": 63 },
  "recommended": { "skill": "READING", "wordCount": 4 },   // a suggestion; null when done
  "skills": [ { "skill": "READING", "status": "AVAILABLE", // | IN_PROGRESS | COMPLETED
      "total": 4, "completed": 0, "remaining": 4,
      "waitingAfterThis": 2,    // due too, beyond one sitting
      "activeSessionId": null,
      "words": [ { "wordId": "…", "text": "path", "meaning": "سبيل", "state": "LEARNING",
                   "completed": false, "incorrectAttempts": null } ] } ],
  "reinforcement": null,        // { selectedMode, words, modes: [{mode, status, available, accuracy}] }
  "film": null,                 // { status: GENERATING|READY|FAILED, title, cycleStart, cycleEnd, opened,
                                //   watched, canRetry, wordsInFilm, words, reviewStatus, reviewAccuracy }
  "freePractice": ["READING", "LISTENING"] }
```

**Duties are started as always,** with `POST /sessions/{skill}/start`, and nothing is
reported back: the mission reads the result the lesson saved.

**Reinforcement** uses one set of words whichever mode is chosen, and asking again
resumes. The round is answered and completed through `/weekly-review/{id}/…`; the passage
is a practice session, whose `targetWords` are empty. `409 EXERCISE_OPEN` while an official
exercise at that skill is unfinished, `409 NO_REINFORCEMENT_TODAY`, `409 MODE_UNAVAILABLE`.

**The film** is made behind the request: read the mission again until `READY`.
`409 FILM_NOT_READY`, `409 FILM_NOT_WATCHED` (the questions, before the end), `409 NO_FILM_TODAY`.
Each line carries its voice as base64 MP3, or `null` when no voice could say it.

None of this changes a word's state, a skill's status or schedule, a level or an exposure.

## Words

> **`Accept-Language`** — every request may carry it (`ar`, `en`; default `ar`).
> It changes what the app *says to* the learner — generated feedback, and which
> instruction key it is expected to render — and never what it teaches them:
> passages, comprehension questions, options and the placement test are English
> whatever it says (ADR-035).

| Method | Path | Body → Response |
|---|---|---|
| GET | `/words/lookup?q=bo` | → `[WordCandidate]` (either language; spelling suggestions when nothing matches; `alreadyAdded` true on a sense the learner owns — ADR-136) |
| GET | `/words/define?w=researching` | → `{query, matchedText, senses:[WordCandidate]}` |
| POST | `/words` | `{senseId, text?, meaning?}` → `Word` — a lexicon sense |
| POST | `/words` | `{text, customMeaning}` → `Word` — a meaning the learner wrote, AI-checked; a rejected meaning is never saved (ADR-072, ADR-074, ADR-112) |
| POST | `/words` | `{text, fromSessionId}` → `Word` — the meaning that passage gave it (ADR-073) |
| GET | `/words?state=LEARNING\|ACTIVE\|ARCHIVED&skill=&q=&page=&pageSize=&offset=` | → `{items:[Word], total, page, pageSize, hasMore}` — newest first; `skill` keeps the words now at that skill (ADR-148); `offset` (a row) replaces `page` when given; `pageSize` defaults to 50, capped at 100 (ADR-127) |
| GET | `/words/{id}` | → `WordDetail` |
| DELETE | `/words/{id}` | → `204` — the learner removes it (ADR-071) |
| PATCH | `/words/{id}/meaning` | `{meaning}` → `Word` — rewrite the Arabic meaning, keeping the journey (ADR-101, ADR-112) |
| PATCH | `/words/{id}/meaning` | `{meaning, replaceWithSenseId}` → `Word` — swap for the word that meaning belongs to, from the beginning |

Vocabulary writes reject a duplicate active sense or the same case-insensitive
English text and exact saved Arabic meaning with `409 WORD_ALREADY_ADDED`.
An edit whose original meaning or sense changed before saving returns
`409 WORD_CHANGED`. The learner can reopen the word and try again (ADR-138).

> **The meaning may change; the word may not** (ADR-101). Nothing about the
> journey moves — state, current skill, every skill's status, attempts and
> schedule, the exposure count and `addedAt` are all left exactly as they were.
> A word that must start again does so by being replaced, not by being edited.
>
> Two authorities answer "is this still the same word", in this order
> (ADR-130):
>
> * **the dictionary**, when the wording is one of *this* word's own senses —
>   that sense is adopted, with its definition, part of speech and band;
> * **the checker**, for any other wording. Accepted → the meaning is stored
>   with the checker's part of speech, definition and CEFR band for it.
>   Refused → `409 MEANING_IS_ANOTHER_WORD` with `candidates: [WordCandidate]`
>   when the dictionary files the wording under another word (the swap offer),
>   otherwise `409 MEANING_REJECTED` with the meanings it would accept. Final
>   (ADR-112) — the word keeps the meaning it had.
>
>   The dictionary filing a wording under another word no longer refuses it
>   by itself: an Arabic word is the meaning of many English ones, and
>   `associated → مرتبط` was refused as "the meaning of `relatum`".
>
> The sense id travels with the meaning when the new wording is another sense of
> the same word, so the stored English definition still describes what the
> learner says it means. `409 WORD_ALREADY_ADDED` when they already own that
> sense. Sending the meaning it already has is a no-op: nothing is asked and
> nothing is written.
>
> The swap is one request because it is one decision — the old word is deleted
> and the new one added in the same transaction, so a learner who agreed to it
> cannot end up holding both, or neither.

> **Lookup searches from either side and never invents an entry.** `bo` returns
> every sense whose word starts with those letters, each row carrying the word,
> its CEFR level and the Arabic meaning of *that sense*. Beyond the prefix:
>
> * a query written in Arabic searches the **meanings** and returns the English
>   words that carry them — `يذهب` → `go` — with diacritics folded off both
>   sides (ADR-034);
> * when nothing starts with what was typed, irregular and inflected forms are
>   resolved, so `went` → `go` and `children` → `child` (ADR-033);
> * a single letter is matched **exactly**, so `a` and `I` are addable while one
>   letter still never returns the dictionary.
>
> If nothing matches, the response contains only candidates with
> `isSpellingSuggestion: true`, or is empty. That is no longer the end of the
> road: the word can still be added with a written meaning, and the checker
> answers for it instead of the lexicon (ADR-075).
>
> Closed-class words (`is`, `the`, `because`, `what`) carry a part of speech
> WordNet does not use — `pron`, `det`, `aux`, `modal`, `prep`, `conj`, `part`,
> `intj` — because they are authored rather than imported (ADR-033).
>
> **`define` answers one word, not a search.** It is what a tap inside a
> reading passage calls (ADR-022): the word arrives inflected and is resolved
> against the lexicon here, never on the device. `matchedText` is the spelling
> that answered — null, with an empty `senses` array and a `200`, when the
> lexicon has no entry. Proper nouns and numbers appear in generated prose and
> are not an error.
>
> **The list is searched and paged server-side.** `q` matches the word (case
> insensitive) or its Arabic meaning; `total` counts every match, not the page.
> `pageSize` is clamped to 100, and omitting the paging parameters is
> legitimate — they default rather than 400.
>
> **`POST /words` has three ways in, and they differ only in where the Arabic
> meaning comes from.** The word is resolved against the lexicon in all three —
> but on the `customMeaning` path a miss is no longer a refusal (ADR-075).
>
> * **`senseId`** — a lexicon sense. The body is treated as a **lookup key**;
>   the row that gets stored is the lexicon's, so a forged level, definition or
>   part of speech is discarded (ADR-012). A `custom:` id posted here is refused
>   with `BAD_SENSE`.
> * **`customMeaning`** — the Arabic meaning the learner typed (ADR-072). The
>   word is resolved for its level, part of speech and English definition; the
>   meaning is stored as written. Refused with `MEANING_NOT_ARABIC` (400) if it
>   is not Arabic — every skill marks answers against this string.
>
>   **The word need not be in the lexicon** (ADR-075). When it is not, the
>   checker is asked a second question — *is this English, and what kind of word
>   is it* — and supplies the level, part of speech and English definition the
>   lexicon could not. A string it does not recognise is `WORD_NOT_RECOGNIZED`
>   (409), carrying `correctedWord` when it can name the spelling that was meant:
>
>   ```json
>   { "error": { "code": "WORD_NOT_RECOGNIZED",
>                "message": "كلمة \"recieve\" مكتوبة بشكل خاطئ، والصحيح هو \"receive\".",
>                "correctedWord": "receive" } }
>   ```
>
>   Final: nothing downstream can teach a string that is not a word. A word the lexicon *does* hold is never
>   re-judged — the model does not get to refuse a dictionary entry.
>
>   **This path, and only this path, is checked by the AI** (ADR-074). A
>   disagreement is `MEANING_REJECTED` (409) carrying the checker's own sentence
>   plus `suggestions` (meanings it would accept) and `corrected` (their wording
>   with its spelling fixed, when that was the only problem):
>
>   ```json
>   { "error": { "code": "MEANING_REJECTED",
>                "message": "كلمة \"إنسان\" تعني human، بينما \"book\" تعني كتاباً…",
>                "suggestions": ["كتاب", "حجز", "سجل"],
>                "corrected": null } }
>   ```
>
>   Final (ADR-112): nothing is saved until the learner writes a wording the
>   checker accepts or picks a suggestion. There is no `acceptAnyway`; an older
>   client that sends it is ignored and refused the same way. If the checker is
>   unreachable, nothing is saved: `MEANING_CHECK_UNAVAILABLE` (503). There is
>   no fallback, deliberately.
>
>   For a meaning the learner writes, the checker also **describes** it: part
>   of speech, English definition and CEFR band come from its answer, the
>   lexicon filling only what it left out (ADR-129). A lexicon sense is taken
>   whole and the model is not asked.
>
>   **A word is stored whole or not at all** (ADR-131): meaning, English
>   definition, part of speech and band, every one present. An accepted
>   answer missing any of them is asked again (`MeaningCheckAttempts`, 2), and
>   still incomplete it is `503 MEANING_CHECK_UNAVAILABLE` with nothing stored
>   — the same "try again in a moment" as an outage. The same holds for
>   `PATCH /words/{id}/meaning`: the word keeps everything it had.
> * **`fromSessionId`** — the meaning that session's passage gave the word
>   (ADR-073). **No meaning is sent.** The server reads it from the glossary it
>   stored when it generated the passage; a meaning in the body is ignored.
>   `NOT_IN_PASSAGE` (404) for a word the generator did not gloss, which the
>   client answers by offering the ordinary dictionary instead.
>   The passage's meaning is stored as it is, but its English definition, part
>   of speech and band come from one checker call made at this moment
>   (ADR-130) — not from the lexicon's commonest sense. Whole or not at all
>   (ADR-131): checker unreachable → `503 MEANING_CHECK_UNAVAILABLE`, nothing
>   stored; meaning disputed out of its sentence, or never described
>   completely → `404 NOT_IN_PASSAGE`, which the client already answers with
>   the dictionary sheet.
>
> Errors shared by all three: `BAD_WORD` (400) for a missing word;
> `WORD_NOT_FOUND` (404) when the word — or the sense — is not in the lexicon;
> `WORD_ALREADY_ADDED` (409) when this learner already has that word with that
> meaning. Deleted words are invisible to the duplicate check, so a word the
> learner removed can be added again (ADR-071).
>
> **`DELETE /words/{id}` is a state change, not a removal.** `204`, and the word
> leaves every learner-facing response — this list, sessions, the weekly review.
> The row and its whole history stay for the Owner's analytics, which is why
> rule R8 is not in tension with it: R8 forbids the *system* removing a word
> (ADR-071). `404` for a word belonging to another learner — never `403`, so the
> id confirms nothing. Deleting an already-deleted word answers `204`: a retry
> is not a failure. An open session that included the word finishes normally and
> applies nothing to it.
>
> **Identity is the sense, not the word.** `book = كتاب` and `book = يحجز` are
> different synsets and therefore independent vocabulary items with independent
> journeys; adding either one twice is a duplicate.

```jsonc
// WordCandidate — one sense
{ "senseId":"oewn-06410904-n",
  "text":"book", "meaning":"كتاب", "definitionEn":"a written or printed work…",
  "partOfSpeech":"noun", "suggestedLevel":"A1", "isSpellingSuggestion": false,
  // True only from /words/lookup, for a sense the asking learner already owns
  // (same sense, or same text and meaning). Deleted words do not count. ADR-136.
  "alreadyAdded": false }

// Word
{
  "id":"w_1", "senseId":"oewn-03862676-n",
  "text":"operating system", "meaning":"نظام تشغيل",
  "definitionEn":"software that manages hardware and software resources",
  // `partOfSpeech` is the lexicon's own code — `n`, `v`, `a`, `r`, and the
  // closed-class `prep`/`det`/`pron`/`conj`/`aux`/`modal`/`intj`/`part`. The
  // client names it in the learner's language; it is never shown raw (ADR-056).
  //
  // `form` says which inflection this entry is — "past", "pastParticiple",
  // "ing", "plural" — or is absent for the plain word. A key, not a sentence,
  // for the same reason: the learner reads it in their own language (ADR-035).
  "partOfSpeech":"noun", "form":null,
  "cefrLevel":"B1", "state":"LEARNING",
  "currentSkill":"READING", "addedAt":"2026-08-12T09:10:00Z",
  "nextEligibleAt":"2026-08-12T09:10:00Z", "exposureCount":0,
  "skills":[ {"skill":"READING","status":"AVAILABLE","availableAt":"…","attempts":0},
             {"skill":"LISTENING","status":"PENDING","availableAt":null,"attempts":0} /* … */ ]
}

// WordDetail = Word + { "events": [{"type":"SKILL_PASSED","skill":"READING","createdAt":"…"}] }
```

## Notifications

| Method | Path | Body → Response |
|---|---|---|
| POST | `/notifications/sync` | `SyncRequest` → `{notifications:[PlannedNotification], preferences:NotificationPreferences}` (ADR-147) |
| GET | `/notifications/preferences` | → `NotificationPreferences` |
| PUT | `/notifications/preferences` | the whole object → as saved. `400` `QUIET_HOURS_COVER_TIME`, `INVALID_TIME`, `INVALID_QUIET_HOURS` |
| GET | `/notifications/daily` | app versions before 1.5.0 only → `{reminders:[{slot, date, hour, minute, kind, message, count}]}` (ADR-076, ADR-090) |

```jsonc
// SyncRequest
{ "timeZone": "Asia/Aden",      // IANA. Unknown or absent: the X-WordOS-Utc-Offset header is used
  "allowed": true,              // the phone's own permission
  "enabled": true,              // the switch kept on the phone before 1.5.0; read once, for a learner with no preferences
  "reports": [                  // ≤ 100. Repeating one is harmless; another learner's id is ignored
    { "id": "…", "event": "DELIVERED" },
    { "id": "…", "event": "OPENED", "at": "2026-12-21T17:02:11Z" },
    { "id": "…", "event": "FAILED", "reason": "not_fired" } ] }  // not_fired | not_allowed

// PlannedNotification — finished text, in the Accept-Language of the request
{ "id": "…", "type": "SKILL_READY",   // SKILL_READY | DAILY_MISSION | VOCABULARY_REVIEW | WEEKLY_FILM | PROGRESS
  "title": "Your Listening skill is ready!", "body": "You have 2 words waiting for you. Let's practise!",
  "deepLink": "/session/listening",   // /session/{skill} | /mission | /weekly-review | /weekly-film | /add-word
  "localTime": "2026-12-23T20:00" }   // the learner's own clock, no zone

// NotificationPreferences
{ "notificationsEnabled": true, "preferredTime": "EVENING",   // MORNING | AFTERNOON | EVENING
  "timeZone": "Asia/Aden", "quietHoursStart": "22:00", "quietHoursEnd": "07:00",
  "skillNotificationsEnabled": true, "reviewNotificationsEnabled": true,
  "dailyMissionNotificationsEnabled": true, "weeklyFilmNotificationsEnabled": true,
  "progressNotificationsEnabled": true,
  "weeklyFilmAvailable": false,                                // read only: whether the film is switched on
  "times": [{"time": "MORNING", "hour": 8}] }                 // read only
```

> **There is no push.** The phone raises these itself, offline and with the app
> closed, so the server writes them in advance and the phone only schedules (R1).
>
> * The response **replaces** everything pending. An empty list clears it.
> * Asked for when the app arrives, when it is left after a change, and when a
>   lesson or review is left after one.
> * The same notification keeps its `id` between calls, reworded if its numbers moved.
> * Not announced as a change (ADR-094), or it would call for itself.

## Skill sessions

| Method | Path | Body → Response |
|---|---|---|
| POST | `/sessions/{skill}/start?practice=` | — → `SkillSession` |
| GET | `/sessions/{id}` | — → `SkillSession` (resume where the learner was) |

| POST | `/sessions/{id}/answer` | `{itemId, answer}` → `AnswerResult` |
| POST | `/sessions/{id}/writing` | `{itemId, answer}` → `WritingEvaluation` |
| POST | `/sessions/{id}/speaking/turn` | `{transcript}` → `SpeakingTurn` — `isFinal` only once every word has been used (or the safety stop); a word counts only when used in an answer, never in a request for a question or an explanation (ADR-113) |
| POST | `/speech/transcribe` | raw audio (`Content-Type: audio/mp4`, …) → `{text}` — a draft for the learner to correct (ADR-107) |
| POST | `/speech/synthesize` | `{text}` → `{audio, mimeType, durationMs, words[{start, end, charStart, charEnd}], timing}` — Edge's Ava voice, Gemini behind it (ADR-108, ADR-110) |
| POST | `/sessions/{id}/level` | `{level}` → `SkillSession` — re-levels the session (ADR-030, ADR-038) |
| POST | `/sessions/{id}/complete` | — → `SessionResult` |
| POST | `/sessions/{id}/abandon` | — → `204` |

Writing passes when the learner uses the intended sense in an understandable
sentence. Minor grammar slips can still pass. If meaning cannot be checked,
the server returns `503 WRITING_CHECK_UNAVAILABLE` and leaves the current
task and attempt count unchanged (ADR-138).

> **`POST /sessions/{id}/level`** behaves differently by skill, because the
> skills differ in what a level *is*:
>
> * **Reading, Listening** — the same passage is re-told at the new level and its
>   questions regenerated. Refused with `SESSION_STARTED` once the learner has
>   answered anything, because re-telling replaces the items their answers belong
>   to. A Listening passage is re-told at the new level's **listening** length,
>   which is set in seconds (ADR-122).
> * **Speaking, Writing** — nothing is regenerated. The level is an input to what
>   happens next: the tutor's next reply, or the rewrite the learner is shown
>   after they write. Allowed at any point.
> * **Spelling** — `LEVEL_NOT_ADJUSTABLE`. It carries no CEFR band of its own;
>   its content follows Reading (ADR-008).
>
> In every allowed case the chosen level is also written to the learner's
> **user-selected** level for that skill, so Settings and the Hub agree with the
> session. The **system-validated** level is untouched: it is earned from
> performance, and a tap is not performance (R6).

`GET /sessions/{id}` exists because the client holds no session state (R1):
after a crash or a backgrounded app it asks the server where it was. The stored
content is replayed, never regenerated — a second generation would produce a
different passage.

`start` returns `409 NO_WORDS_DUE` when the spaced gap has not elapsed. An
unfinished session for the same skill is **resumed**, so words are never
consumed twice, and that is now enforced by a unique index rather than by a
check — simultaneous starts yield one session and one AI call, and the losers
receive the winner's session (ADR-063). A request that arrives while the winner is
still generating gets `409 SESSION_STARTING` — the session exists but has
nothing in it yet, and handing back a half-built one would be an empty screen.
`409 SESSION_RACE` covers the vanishing case where the winner finishes in
between. Both mean the same thing to a client: ask again in a moment.

`abandon` deletes the session and leaves its words due. It refuses a session
that has already been completed — `409 SESSION_COMPLETE`, the same answer every
other session route gives — because deleting a finished session destroys the
record of what happened in it.

`?practice=true` asks instead for a session with no vocabulary attached — real
content and real comprehension questions, `isPractice: true`, no target words,
and no effect on any word or level (ADR-023). Reading and Listening only;
anything else still answers `409`. Never substituted silently: a plain `start`
with nothing due is still `NO_WORDS_DUE`.

An open practice session **stands aside** for a `start` that asks for real words
when any are due, and expires after `PracticeSessionExpiryHours` (24). It is
kept when nothing is due — being told there is nothing to do must not also cost
the learner the practice they were half-way through.

> **`POST /speech/transcribe`** takes the recording itself as the body — no
> multipart — typed `audio/mp4`, `audio/m4a`, `audio/aac`, `audio/wav`,
> `audio/ogg`, `audio/webm`, `audio/mpeg` or `audio/flac`. It needs a signed-in
> learner and no session, and changes nothing: the text is shown to the learner
> to read and correct, and only what they send through `speaking/turn` counts.
> `text` is empty when nobody spoke. Errors: `415 UNSUPPORTED_AUDIO`,
> `400 EMPTY_AUDIO`, `413 AUDIO_TOO_LARGE` (over `Capacity:MaxAudioBytes`, 8 MB),
> `503 SPEECH_UNAVAILABLE` (no engine answered — offer typing), `503 AI_BUSY`.

> **`POST /speech/synthesize`** speaks a tutor reply or a piece of a Listening
> passage (≤ `Capacity:MaxSpeechChars`, 1500). `audio` is base64 — MP3, or WAV
> when the server has no encoder; `words` holds every word of `text` in order,
> with its time in milliseconds and its character span **in the text exactly as
> sent** (it is not trimmed). `timing` is `aligned` (from the voice's own word
> marks, or measured from the audio) or `estimated`. Which voice spoke is
> the server's choice (`TTS_PROVIDERS`, ADR-110) and is not part of the contract.
> Errors: `400 EMPTY_TEXT`, `413 TEXT_TOO_LONG`, `503 VOICE_UNAVAILABLE` (the app
> speaks with the phone's voice), `503 AI_BUSY`.

Rate limits: `start`, `writing`, `speaking/turn`, `speech/transcribe` and
`speech/synthesize` cost
provider calls and carry the tight budget; `answer` and `complete` do not and are covered by the global
per-user limiter.

```jsonc
// SkillSession — one shape, skill-specific parts nullable
{
  "id":"s_1", "skill":"READING", "levelUsed":"B1",
  "isPractice": false,                          // true → owns no words (ADR-023)
  // The language this session's own task instructions are given in, or null for
  // the learner's (ADR-088). "EN" on a WRITING session at B1 and above; never
  // set on any other skill. The client renders what it is handed — the decision
  // is the level's, and the level lives here (R1). It moves the instruction
  // only: the buttons and headings around it stay in the interface language.
  "instructionLanguage": null,
  "content": {                                  // READING / LISTENING only
     "text":"Ahmed was studying computer science…",
     "revealTextAfterTest": false,              // true for LISTENING
     // Where the session's own words sit in the text, so the client marks them
     // without searching for them (R1). Ordered; `length`, not an end offset.
     "targetSpans":[{"wordId":"w_1","start":72,"length":16}]
  },
  "targetWords":[{"wordId":"w_1","text":"operating system","meaning":"نظام تشغيل"}],
  "items":[
    // Reading and Listening always carry EXACTLY five COMPREHENSION items,
    // before any TARGET_WORD item.
    {"id":"it1","type":"COMPREHENSION","wordId":null,
     "prompt":"What was Ahmed studying?","options":["…","…","…","…"]},

    // READING target word: the three sentences around it, so the learner
    // infers the meaning from context rather than recalling a translation.
    {"id":"it6","type":"TARGET_WORD","wordId":"w_1",
     "context":{"before":"He had never used Linux before.",
                "sentence":"The operating system is the interface between…",
                "after":"Everyone in the group wrote that down."},
     "prompt":"What does \"operating system\" mean here?",
     // The register follows the learner's band (ADR-088), not the skill:
     //   A1–A2+   the Arabic meaning, as below
     //   B1–B2    a plain-English definition, written for this sentence
     //   B2+ …C2  the dictionary's own definition, unchanged
     // All four options are always in one language — a single line in the other
     // script marks itself out and the question can be passed without knowing
     // the word.
     "options":["نظام تشغيل","لوحة مفاتيح","شبكة الإنترنت","برنامج رسم"]},

    // LISTENING target word: the same three sentences, spoken and never shown.
    // `context` is null; the client must not render `audioText` as text.
    {"id":"it7","type":"TARGET_WORD","wordId":"w_1",
     "context": null,
     "audioText":"He had never used Linux before. The operating system is…",
     "prompt":"What does \"operating system\" mean here?",
     "options":["…","…","…","…"]},

    {"id":"it8","type":"SPELLING_TASK","wordId":"w_1",
     "clue":"software that manages a computer's resources",   // = hints[0].text
     "clueKind":"DEFINITION_EN",                              // = hints[0].kind
     // The hint ladder, easiest last. The client shows hints[0] as the clue and
     // reveals one more rung per press; it never picks the help itself
     // (ADR-032). Rungs with nothing to say are absent, so the array is
     // between one and five entries long and always ends at LETTER_COUNT.
     "hints":[
       {"kind":"DEFINITION_EN","text":"software that manages a computer's resources"},
       {"kind":"SIMPLIFIED_DEFINITION","text":"software that manages a computer"},
       {"kind":"SYNONYM","text":"OS"},
       {"kind":"ARABIC_MEANING","text":"نظام تشغيل"},
       {"kind":"LETTER_COUNT","text":"15"}],
     "letters":["o","p","e","r","a","t","i","n","g"],   // shuffled, with decoys
     "inputMode":"LETTER_TILES"},                       // always, at every level
    {"id":"it9","type":"WRITING_TASK","wordId":"w_1",
     "clue":"نظام تشغيل",
     "prompt":"Write one sentence using \"operating system\"."}
  ],
  "conversation": {                              // SPEAKING only
     "opening":"Hi Ahmed! What are you studying this week?",
     // The whole exchange. Empty on a fresh session, populated on a resumed
     // one — the client keeps no transcript, so anything omitted here is lost
     // to a learner who comes back.
     "turns":[ {"fromAi":true,"text":"Hi Ahmed! …"},
               {"fromAi":false,"text":"I read a research paper…"} ]
  },
  "progress": { "nextItemId":"it1", "remaining":7, "answered":0, "total":7,
                // Whether anything has been attempted — NOT the same as
                // `answered`, because a wrong answer requeues and clears
                // nothing. Resuming uses this to know the passage/audio step is
                // already behind the learner.
                "attempted": false },
  "usedAiFallback": false      // true when the AI service was unreachable
}
// options are ALREADY SHUFFLED by the backend (R7); the client must not reorder them.
// A SPEAKING session has no `items` at all — it is a conversation, driven by
// `speaking/turn` until `isFinal`.

// AnswerResult — the server owns the queue, including retries
{ "itemId":"it2", "isCorrect": false, "correctAnswer":"نظام تشغيل",
  "wordId":"w_1",
  "explanation":"\"operating system\" means نظام تشغيل. Software that manages…",
  "requeued": true,            // comes back later in THIS session
  "attemptNumber": 1,
  "progress": { "nextItemId":"it3", "remaining": 7,
                "answered": 4, "total": 11, "attempted": true } }

// WritingEvaluation — the AI supplies the observations; `passed` is the
// backend's own decision (R2). See ADR-015.
{ "itemId":"it4", "passed": true, "usedWord": true, "meaningCorrect": true,
  "usageCorrect": true, "understandable": true, "grammarNote":"minor",
  "feedback":"Your sentence is correct. A more natural B1 version would be…",
  "suggestion":"The operating system manages the computer's hardware.",
  "requeued": false, "attemptNumber": 1,
  "progress": { "nextItemId":null, "remaining":0, "answered":1, "total":1 } }

// SpeakingTurn
{ "aiMessage":"Interesting — how does an operating system help you?",
  "isFinal": false,
  "wordsUsed":["operating system"],   // recognised across the whole transcript
  "remaining":["interface"] }         // this session's words only (ADR-050)

// SessionResult
{ "sessionId":"s_1", "skill":"READING",
  "comprehension": {"correct":4,"total":5},
  "words":[ {"wordId":"w_1","text":"operating system","meaning":"نظام تشغيل",
             "passed":true,
             "newStatus":"PASSED","nextSkill":"LISTENING",
             "nextEligibleAt":"2026-08-14T09:00:00Z","becameActive":false,
             "firstAttemptCorrect": true, "attemptsInSession": 1} ],
  "durationMs": 214000,
  "usedAiFallback": false }
```

Two flags mean **nothing was applied to this word**, and neither is a failure:

| Flag | Meaning |
|---|---|
| `superseded` | The word moved on elsewhere — finished at this skill in another session, or its schedule was brought forward. This session is no longer the one deciding (ADR-043). |
| `untouched` | This session never asked about the word: no item of its own was attempted, or — for Speaking — the learner never took a turn. Completing early no longer fails words nobody was shown (ADR-063). |

In both cases `newStatus` and `nextEligibleAt` describe the word as it stands,
`passed` is `false`, and the client shows neither a pass nor a fail.

### The in-session learning loop

A wrong answer is **recorded and repeated**, never discarded (demo review
§29–31, §47–48):

1. The item is pushed to the **end** of the queue and comes back before the
   session ends. `requeued: true` says so, and the UI tells the learner.
2. `explanation` is returned on **every** attempt, right or wrong, so an item is
   left understood rather than merely scored.
3. Only a **first-attempt** success passes the word for that skill
   (`firstAttemptCorrect`). A later success still counts as reinforcement, but
   the word is rescheduled — it is never dropped.
4. An item is retried at most **3 times** per session (configurable). The cap is
   what stops a struggling learner looping forever.
5. `POST /sessions/{id}/answer` and `/writing` reject anything that is not the
   current item with `ITEM_NOT_CURRENT` (409), so a retry after a dropped
   connection cannot corrupt the attempt counters.

Speaking has no queue: a word passes when the learner used it in a turn
substantial enough to judge (ADR-016).

## Weekly review

| Method | Path | Body → Response |
|---|---|---|
| POST | `/weekly-review/start` | — → `WeeklyReviewSession` |
| POST | `/weekly-review/practice/start` | — → `WeeklyReviewSession` (`isPractice: true`) |
| POST | `/weekly-review/{id}/answer` | `{itemId, answer}` → `ReviewAnswerResult` |
| POST | `/weekly-review/{id}/complete` | — → `WeeklyReviewResult` |

```jsonc
// WeeklyReviewSession
//
// Asks only about words that have had a week to settle and have not been
// recalled correctly yet, oldest first, at most 50 at a time (ADR-089,
// ADR-099). A word named right on the first attempt is retired for good; one
// that was missed ripens again a week after the challenge that missed it.
// `start` answers 409 REVIEW_NOT_READY while a learner's words are still
// ripening, and 409 REVIEW_NOTHING_TO_REVIEW when they have recalled
// everything — two situations, and only one of them has a date to wait for.
{ "id":"wr_1", "periodStart":"2026-08-05T00:00:00Z", "totalWords": 23,
  "wordsWaitingAfterThis": 13,     // ripe words behind the cap of fifty
  "isPractice": false,
  "purpose": "WEEKLY",             // | PRACTICE | REINFORCEMENT | FILM (ADR-145)
  "answered": 0,                   // above zero only when a mission's round is resumed
  // kind: MEANING | CONTEXT | GAP | STORY. Only the film's questions use the last
  // three. `context` is the line asked about; `wordId` is null for STORY.
  "queue":[ {"id":"ri1","wordId":"w_1","kind":"MEANING","context":null,"prompt":"operating system",
             "options":["نظام تشغيل","كرة","قاعدة بيانات","متصفح"]} ] }

// ReviewAnswerResult — a wrong answer returns the item to the END of the queue
{ "itemId":"ri1","isCorrect":false,"correctAnswer":"نظام تشغيل",
  "requeued": true, "remaining": 7,
  "nextItem": {"id":"ri2","wordId":"w_2","prompt":"interface","options":["…"]} }

// WeeklyReviewResult — measurement only, no pipeline change (R9)
{ "reviewId":"wr_1","totalWords":23,"firstPassCorrect":20,"weeklyScore":0.87,
  "totalAttempts":29, "isPractice": false }
```

**Practice (ADR-120).** `practice/start` goes over the words of the learner's
latest finished review (those not deleted since), and is answered and completed
through the same `answer` and `complete` calls. A practice records nothing:
no word is marked reviewed or retired, no exposure is counted, no completed
review is logged, and its score is returned for display only. Starting one
replaces an unfinished practice and never an unfinished review. `409
PRACTICE_NOTHING_TO_PRACTISE` before any review is finished.

Every word added in the period is included, whatever state it reached: the
question is what the learner remembers, not how far the word travelled. Wrong
answers requeue exactly as in a session, but `weeklyScore` counts **first
attempts only**.

Nothing here writes a skill status, a schedule, a level or a word state. The one
word-level write is the exposure counter, which is a priority signal and never a
limit (R8). `start` returns `409 NO_WORDS_IN_PERIOD` when the week was empty.

## Settings & configuration

| Method | Path | Body → Response |
|---|---|---|
| GET | `/settings` | → `UserSettings` |
| PATCH | `/settings/skill-level` | `{skill, level}` → `SkillLevel` *(user-selected only; `SKILL_NOT_LEVELLED` 400 for `SPELLING`)* |
| PATCH | `/settings/daily-target` | `{skill, target}` → `SkillLevel` |
| PATCH | `/settings/spelling-hints` | `{start: "AUTO" \| "DEFINITION_EN" \| "SIMPLIFIED_DEFINITION" \| "SYNONYM" \| "ARABIC_MEANING"}` → `{start, automaticStart}` — where every Spelling word's hints start; `LETTER_COUNT` is refused (ADR-115). `/me` carries the same object as `spellingHints`. Skill levels everywhere come in pipeline order (ADR-114). |
| PUT | `/me/interests` | `{interests:[…]}` → `UserProfile` |
| GET | `/config` | → `PublicConfig` |

```jsonc
// PublicConfig — client-visible tunables (never client-enforced business rules)
{ "skillIntervalDays":2, "minDailyTarget":5, "maxDailyTarget":15,
  "defaultDailyTarget":10, "cefrLevels":["A1","A1_PLUS", "…"],
  "skillsOrder":["READING","LISTENING","SPEAKING","SPELLING","WRITING"],
  "weeklyReviewPeriodDays":7 }
```

## Admin (`role = OWNER` only)

| Method | Path | Response |
|---|---|---|
| GET | `/admin/overview?days=` | `AdminOverview` |
| GET | `/admin/users?q=&days=&page=&pageSize=` | `{items:[AdminUserSummary], total, page, pageSize, hasMore}` |
| GET | `/admin/users/{id}` | `AdminUserDetail` |
| GET | `/admin/users/{id}/words?state=&q=&page=` | `{items:[AdminWord], total, hasMore}` |
| POST | `/admin/users/{id}/advance-schedule` | `{days}` (1–30, default 2) → `{days, wordsShifted, skillsDueNow}` — brings waiting skills forward for testing; moves scheduled dates only and is logged (ADR-037) |
| GET | `/admin/users/{id}/placement` | placement evidence + initial-vs-current levels |
| GET | `/admin/words/{wordId}` | one word's journey, for any learner |

`AdminUserDetail.levelChanges` carries the level history, with `changeType`
separating `USER_MANUAL_CHANGE` from `SYSTEM_VALIDATED_CHANGE` — the gap between
what a learner claims and what the system proved is the metric
(`MVP Core.txt` §60). `AdminUserDetail.activity` is the last fifty rows of the
activity log (ADR-025) — the raw trail behind every figure beside it.

> **`days` is a window, not a filter on one column.** 1 means today, and the
> window starts at midnight UTC so a count does not slide with the hour the
> Owner looks. Membership is answered from the activity log: "active in the
> last 5 days" means the learner did something, not that their `lastLoginAt`
> happens to fall inside it.
>
> Windowing scopes what it should — words added, sessions, per-skill outcomes —
> and deliberately not `pipelineCompletionRate`, which needs five skills and
> four two-day gaps to move and would read as a collapse over a short window.

> **The word views are the mirror of My Words.** The learner's own screen hides
> the pipeline states because they are internal machinery (Part 2 §42); these
> exist to inspect exactly those. `/admin/words/{wordId}` is read from the
> append-only word event log, so a word that failed Reading twice before passing
> shows all three events — its current row remembers only the ending.

> **Placement evidence is the audit trail for a level.** Each answer carries the
> item, its CEFR band, the domain it measured, the partial-credit score, and — for
> free-text and spoken items — the learner's own words. Multiple-choice items
> deliberately store no raw answer: the score already says which option was
> picked. `testVersion` stamps which item bank produced the result, because a
> result from an older bank is not comparable to a current one.

> **Authorization is server-side.** A caller whose role is not `OWNER` gets
> `403 FORBIDDEN` from every one of these, regardless of what the client renders.
> Hiding the UI is not the access control. There is no client-reachable path to
> becoming an `OWNER`; registration always creates a `USER`.

```jsonc
// AdminOverview — the metrics named in MVP Core §57 and §60
{
  "userCount": 12, "activeToday": 5, "activeThisWeek": 9,
  "wordsAddedTotal": 431,
  "averageWordsPerUserPerDay": 6.4,
  // Learners only, here and in every figure below: an Owner trying the product
  // is not part of how the audience is doing (ADR-052).
  "averageSessionsPerUser": 11.2, "averageSessionDurationMs": 214000,
  // The middle session. Shown in preference to the mean, which a handful of
  // sessions finished the next morning drag by two orders of magnitude.
  "medianSessionDurationMs": 16000,
  "pipelineCompletionRate": 0.34,        // added → Active
  "aiFallbackRate": 0.02,                // AI calls scored by the fallback
  "skillStats": [
    // `sessionsCompleted` counts sessions; `wordsPassed`/`wordsFailed` count
    // *attempts* on words. The three never sum — a session covers several
    // words — and `wordsDecided` is the count first-attempt accuracy belongs
    // over: distinct words this skill has passed or failed at least once
    // (ADR-052).
    { "skill":"READING", "sessionsCompleted":48,
      "wordsPassed":41, "wordsFailed":7,
      "firstAttemptPasses":38, "wordsDecided":44 }
  ],
  "levelDistributions": [                // SPELLING is absent — no CEFR band
    { "skill":"READING", "counts": { "A2": 3, "B1": 6, "B2": 3 } }
  ],
  "topInterests": [
    { "interest":"technology", "userCount":8, "isCustom":false },
    { "interest":"تصوير فوتوغرافي", "userCount":1, "isCustom":true }
  ]
}

// ── Feedback (ADR-053) ───────────────────────────────────────────────────────
//
// | POST  | `/feedback`                | `{body, appVersion?, platform?, category?}` → `{id, sentAt}` — `category` ∈ READING · LISTENING · SPEAKING · WRITING · SPELLING · WEEKLY_REVIEW · ADD_WORD · OTHER; unknown values are dropped, not refused (ADR-125) |
// | GET   | `/admin/feedback?status=`  | → `{items, total, unread, page, hasMore}` |
// | PATCH | `/admin/feedback/{id}`     | `{handled}` → `{id, status, handledAt}` |
//
// Asymmetric on purpose: any signed-in learner may POST, and there is no call
// anywhere that returns feedback to a learner — their own included. Reading is
// Owner-only and refused with 403 for everyone else. `body` is capped at 4 000
// characters and stripped of control characters; it is stored as written and
// rendered as text, never interpreted.

// FeedbackMessage
{ "id":"f_1", "body":"The microphone does nothing.", "status":"NEW",
  "createdAt":"…", "handledAt":null,
  "appVersion":"1.2.0", "platform":"ios",
  "user": { "id":"u_2", "displayName":"سالم", "email":"a@b.c",
            "phoneCountryCode":"967", "phoneNumber":"770112233" } }

// AdminUserSummary
// `lastActiveAt` is the last thing the account *did*, from the activity log —
// not its last sign-in, which is one moment and misses a week of study after
// it (§34–§35, ADR-052). `sessionsCompleted` had been specified here from the
// start and simply never implemented, so the client read every row as zero.
{ "id":"u_2", "displayName":"Ahmed Bawazir", "email":"a@b.c", "role":"USER",
  "createdAt":"…", "lastActiveAt":"…",
  "wordsTotal":63, "wordsActive":12, "sessionsCompleted":31 }

// AdminUserDetail — the complete journey (MVP Core §58–59)
{
  "summary": { /* AdminUserSummary */ },
  "interests": ["technology","تصوير فوتوغرافي"],
  "levels": [ /* SkillLevel — spelling's are null */ ],
  "spelling": { "itemsAnswered":0, "correct":0, "supportMode":"LETTER_TILES" },
  "wordsLearning":31, "wordsActive":12, "wordsArchived":0,
  "wordsAddedToday":10, "wordsAddedThisWeek":63, "wordsAddedThisMonth":241,
  "skillStats": [ /* SkillStat, this user only */ ],
  "daily": [                              // one row per day, newest last
    { "date":"2026-08-14T00:00:00Z", "wordsAdded":10, "signedIn":true,
      "perSkillCompleted": {"READING":10,"LISTENING":0,"SPEAKING":0,
                            "WRITING":0,"SPELLING":0} }
  ],
  "mistakes": [                           // a wrong answer never deletes a word
    { "wordId":"w_4", "text":"software", "meaning":"برمجيات",
      "skill":"LISTENING", "attempts":2, "lastFailedAt":"…" }
  ],
  "masteredWords": ["operating system"],
  "signInCount": 17
}
```

---

## Telemetry (ADR-125, ADR-143)

| Method | Path | Body → Response |
|---|---|---|
| POST | `/events` | `{events:[ClientEvent], appVersion?, platform?, sentAt?}` → `{accepted, duplicates, rejected, sessionTimeoutMinutes}` |

Any signed-in account. At most **50 events** per request (`400 BATCH_TOO_LARGE`
otherwise). An event whose `name` is not on the phone's list — including the
names only the server writes — is dropped and counted in `rejected`, never
refusing the rest of the batch.

**Safe to repeat.** An event whose `eventId` is already stored is counted in
`duplicates` and skipped, so the phone sends a batch until it is answered. Without
an `eventId` (older builds) the event's own contents identify it, and an
`app_open` with no background since the last one is dropped as a repeat.

`sentAt` is the phone's clock as it sends. With it, each event keeps its real age
up to 30 days, however wrong that clock is. Without it, a timestamp more than a
day from the server's is replaced by the arrival time.

Every request may also carry `X-WordOS-Session` (the application session),
`X-WordOS-Version` and `X-WordOS-Platform`. They are copied onto the events the
server writes while handling it, and nothing else reads them.

```jsonc
// ClientEvent — all fields but `name` optional
{
  "eventId": "6f1c…",             // UUID made when it happened
  "name": "translation_opened",   // the phone's names: docs/11-EVENT-DICTIONARY.md §5
  "at": "2026-10-04T09:12:03Z",
  "appSessionId": "9f2c…",        // one visit to the app
  "sessionId": "…", "wordId": "…", "skill": "READING",
  "attempt": 1, "result": "ok", "durationMs": 1200, "level": "B1", "screen": "session",
  "props": { "word": "garden", "isTarget": false }   // flat scalars only; nested values are dropped
}
```

The answer routes take an optional **`elapsedMs`** — time from the question
appearing to the answer leaving, by the phone's clock — on
`POST /sessions/{id}/answer`, `/sessions/{id}/writing`,
`/sessions/{id}/speaking/turn` and `/weekly-review/{id}/answer`. It is recorded
only; nothing about passing reads it.

What the **server** writes into the same log, always in the transaction of the
change it reports: the learning transitions (`word_added`, `practice_started`,
`learning_session_started` / `_ended`, `skill_attempt_submitted`, `skill_passed`,
`skill_failed`, `skill_retry_started`, `review_completed`, `word_activated`) and
the detail behind a judgement. See `docs/11-EVENT-DICTIONARY.md`.

Two copies of one answer arriving together are one answer: the second gets
`409 ITEM_NOT_CURRENT` and changes nothing.

`SkillSummary.sessions` counts learning sessions (something was answered);
`SkillSummary.started` counts exercises opened, and abandonment is a share of it.

---

## Admin intelligence (`role ∈ {OWNER, ANALYST}`, ADR-125)

The admin website's API, under `/admin/intel`. Read-only over the learning
pipeline: the only writes are notes, saved investigations and the audit trail.
An **Analyst** sees every figure with contact details masked (`a•••@x.com`,
`phone: null`), may search by name only, and is refused `/audit`.

**Global filters** — accepted by every population route:
`days` (default 30) or `from`/`to` (`yyyy-MM-dd`, inclusive, reporting
offset of ADR-052) · `level` (band prefix: `B1` matches B1 and B1+) ·
`skill` · `interest` · `status` (`active`/`inactive`) · `segment` · `userId` ·
`platform` · `version` (the ones a learner was first seen on; `unknown`) ·
`cohort` (any day of a registration week).
Each response carries `period: {from, to, prevFrom, prevTo, days, learners}`;
"previous" is the same-length window immediately before.

**Segments** (cohorts): `joined:N`, `inactive:N`, `active-days:N`,
`weak:<skill>`, `hoarders`, `heavy`, `light`, `frequent`, `rare`, `level:X`,
`interest:X`, `funnel:<stage>` (reached that stage and no further; stages in `docs/13-LEARNING-FUNNEL.md`),
`funnel-reached:<stage>`, `attention:<reason>`.

| Method | Path | Response |
|---|---|---|
| GET | `/admin/intel/meta` | who is asking, whether they see contact details, filter vocabularies, when tracking began |
| GET | `/admin/intel/overview` | `{period, health:[Kpi], engagement:[DayPoint], funnel:[FunnelStage], lifecycle, skills:[SkillSummary], signals:[Signal]}` |
| GET | `/admin/intel/difficulty` | `{period, settings, abandonAfterHours, types, templates, evaluators, versions, skills, ranking, exercises}` (ADR-150) |
| GET | `/admin/intel/learning` | `{period, skills:[{current, previous}], failures:[SkillFailures], categories, levels:{flows, bySkill, byLevel, distribution}, weeklyReview, mostFailedWords}` |
| GET | `/admin/intel/skills/{skill}` | one skill drilled down: `summary, previous, content, failures, byUser, byLevel, daily, attempts, next, words, mostTranslated, levelFlows, byVersion` (`byVersion`: per prompt version and model — ADR-132) |
| GET | `/admin/intel/behavior` | `{period, tracked, friction:[FrictionItem], time, content, mostTranslated, screens, errors}` |
| GET | `/admin/intel/friction/{key}` | `{item, users, outcome:{completed, open, abandoned}, byLevel, bySkill, byDay, performance, content}` |
| GET | `/admin/intel/retention` | `{kpis (D1/D7/D30, returning, recall), cohorts, recall:{curve, bySkill, review, samples, configuredGapDays}, recovery, weeklyReview}` |
| GET | `/admin/intel/funnel` | extra query: `window` (days, optional), `cohortBy` (`week`, `day`) → `{period, windowDays, minimumDaysToActive, inactiveDays, skill, students, words, wordLoss, bySkill, times, breakdowns, cohorts, retentionWindowDays, platforms, versions, weeks}`; `students` and `words` are `{population, tooRecent, stages:[{key, count, conversion, dropOff, share, missing, lost, avgFromStartMs, medianFromStartMs, avgFromPreviousMs, medianFromPreviousMs, timeSample, reasons}], mostLost, steepest}` (ADR-144) |
| GET | `/admin/intel/funnel/stopped` | `stage` (required), `kind` (`word`; default students), the same filters and `window` → `{total, rows:[UserRow]}` or `{total, words}`: those who reached the stage before and not this one, each with its reason. `404 STAGE_NOT_FOUND` |
| GET | `/admin/intel/users?q=&sort=` | `{total, segment, rows:[UserRow]}` (≤ `MaxListedUsers`) |
| GET | `/admin/intel/users/attention` | `{total, groups:[{key, label, description, users:[UserRow + evidence]}]}` |
| GET | `/admin/intel/users/{id}` | User 360 — `header, states, periods, skills, words, levels, feedback, attention, activity` (writes `user.viewed` to the audit trail) |
| GET | `/admin/intel/users/{id}/timeline?verbose=` | `{events:[TimelineEvent]}` newest first, ≤ 600 |
| GET | `/admin/intel/cohorts/compare?a=&b=` | `{a: CohortSide, b: CohortSide}` |
| GET | `/admin/intel/feedback?status=&category=` | `{summary, repeated:[{term, messages}], items:[… notes:[…]]}` |
| POST | `/admin/intel/feedback/{id}/notes` | `{body}` → note |
| PATCH | `/admin/intel/feedback/{id}` | `{handled}` |
| GET | `/admin/intel/inquiries` | history: `{items:[{id, section, question, summary, interpretedBy, createdAt, author, parentId, followUpOn}]}` |
| GET | `/admin/intel/inquiries/{id}` | the `Investigation` exactly as it was shown |
| POST | `/admin/intel/inquiries` | `{section?, question, filter?, parentId?}` → `Investigation` (rate-limited with the expensive routes). With `parentId`, a missing `section`/`filter` is the parent's (ADR-132). `section: "discussion"` reads no data |
| PATCH | `/admin/intel/inquiries/{id}` | `{on: "yyyy-MM-dd" \| null}` — the follow-up date (ADR-132) |
| POST | `/admin/intel/inquiries/{id}/rerun` | the same question over the days since it was asked → a child `Investigation` |
| GET | `/admin/intel/system` | configuration, thresholds, tracking health (24 h), app versions, admins |
| GET | `/admin/intel/validation` | `{period, sessionTimeoutMinutes, events, checks:[{key, label, status, count, meaning, examples}], comparison:[{key, before, after, prevBefore, prevAfter, why}], echoesByVersion, echoesByUser}` — the event log checked, and each figure under its old and new definition (ADR-143). `status`: `ok`, `info`, `warn` (history, handled), `fail` |
| GET | `/admin/intel/audit` | Owner only — last 200 admin actions |

**Skill difficulty (ADR-150).** In addition to global filters, accept
`exerciseType`, `template` and `evaluationVersion`. For this route `version`
selects the app version on the event and `level` the level recorded at exercise
opening. Dates select opening days. Unknown skill returns 400.
The lookup arrays include available filter values. Each skill and
skill/type/template/evaluator group exposes activity and sample counts,
first and overall accuracy, failure, pass, retry and abandonment fractions,
mean and reference response milliseconds, attempts per successful exercise
and per passed word, recovery hours, evaluator errors and affected exercises.
`repeatedEvaluationErrors` filters raw counts even during a complete outage.
A missing denominator gives null. When the sample is too small, `index` is
null, `insufficient` lists the missing thresholds and `flags` is empty.
`ranking` contains eligible skill names ordered by descending index.
Group counts can overlap where an exercise included several kinds of question.

```jsonc
// Investigation — data, interpretation and hypothesis kept apart
{
  "id": "…", "section": "speaking", "sectionLabel": "Speaking", "question": "لماذا ينسحب…؟",
  "summary": "…",                       // the model's, or the rules' when it is unavailable
  "evidence": [{"label": "…", "value": 0.31, "format": "pct", "previous": 0.24, "context": "…"}],
  "charts": [{"id": "failures_speaking", "type": "bar", "title": "…", "unit": "int",
              "labels": ["…"], "series": [{"name": "…", "values": [12, 4]}], "note": null}],
  "affectedUsers": [UserRow], "affectedLabel": "…",
  "where": [{"dimension": "المستوى", "value": "B1_PLUS", "detail": "…"}],
  "comparison": {"title": "…", "aLabel": "الحالية", "bLabel": "السابقة", "rows": [{"label": "…", "a": 0.31, "b": 0.24, "format": "pct"}]},
  "interpretation": ["…"], "hypotheses": ["قد يكون…"], "investigate": [{"title": "…", "why": "…"}],
  "interpretedBy": "ai",                // or "rules"
  "dataNote": "…", "periodFrom": "…", "periodTo": "…"
}
```

> **Every number is the backend's.** The AI service (`POST /ai/admin/investigate`,
> token-guarded like the rest) receives the evidence above — aggregates and chart
> series, never a learner's name, address or words — and returns only prose and
> a choice of which charts answer best. A figure it mentions that is not in the
> evidence is a bug in the prompt, not a fact.

`Investigation` also carries `parentId`, `mode` (`data` | `discussion`) and the
`filter` it was asked under (ADR-132; absent on older saved ones). The evidence
sent to the model carries `conversation` (≤ 4 earlier turns of the thread) and
`priorDecisions` (≤ 8 decisions in the same area or `general`, with status,
verdict and outcome) — `admin-insight-v2`.

### Rewards (ADR-151)

| Method | Path | Body → Response |
|---|---|---|
| GET | `/admin/intel/rewards` | `RewardsPage`: KPIs, shield and stage counts, XP by reason, every achievement with its holders. Takes the global filters |
| GET | `/admin/intel/rewards/settings` | `RewardSettingsView`: settings, defaults, `canEdit`, metrics, categories |
| PUT | `/admin/intel/rewards/settings` | the whole `RewardSettings` → the view. **Owner.** 400 names each refused field. Audited `settings.rewards` |
| PUT | `/admin/intel/rewards/achievements/{KEY}` | `AchievementInput` → 204. Adds it, or rewrites the one with this key. **Owner.** Audited `achievement.add` / `achievement.edit` |

The shapes are in `admin-web/src/api/types.ts`.

### Decide → Implement → Measure (ADR-132)

| Method | Path | Response |
|---|---|---|
| GET | `/admin/intel/definitions` | the dictionary: `{metrics:[MeasureDef], events:[{name, source, where, meaning}], brief:[{requested, status, where, note}], thresholds}` |
| GET | `/admin/intel/notifications?window=` | global filters, and the hours to attribute by (default: the setting) → `{period, windowHours, kpis, totals, byType, byCampaign, byHour, trend, optOut, preferredTimes, users, legacy}` (ADR-147). `legacy` is the old reminders' `{kpis, journey, byKind, …}`, or null |
| GET, PUT | `/admin/intel/notifications/settings` | as `/missions/settings`, over `NotificationSettings`. PUT is Owner only, audited |
| GET | `/admin/intel/notifications/campaigns` | `{canEdit, maxTitle, maxBody, situations:[{situation, type, typeLabel, deepLink, variables}], campaigns:[{id, campaignName, situation, language, titleTemplate, bodyTemplate, isActive, previewTitle, previewBody, …}]}` |
| POST | `/admin/intel/notifications/campaigns` | `{campaignName, situation, language, titleTemplate, bodyTemplate}` → the campaign. Owner only |
| PUT | `/admin/intel/notifications/campaigns/{id}` | `{titleTemplate, bodyTemplate, isActive}` → the campaign. Owner only; 400 for a variable the situation does not have |
| GET | `/admin/intel/missions` | global filters → `{period, kpis, byType, modes, trend, hardest, films}` (ADR-145) |
| GET | `/admin/intel/missions/settings` | `{settings, defaults, updatedAt, canEdit}` |
| PUT | `/admin/intel/missions/settings` | the whole `settings` object → as above. Owner only, audited. 400 names the fields out of range |
| GET | `/admin/intel/users/{id}/days/{yyyy-MM-dd}` | one reporting day: `{date, phoneReported, summary, skills, wordsAdded, events:[TimelineEvent]}` (audited as `user.viewed`) |
| GET | `/admin/intel/decisions?status=&area=&q=` | `{items:[DecisionRow], counts:{proposed, active, due, closed}}`. Reading it first measures any decision whose review date has passed; `reviewState` ∈ `scheduled, unscheduled, due, measured, done` |
| GET | `/admin/intel/decisions/{id}` | `{decision, inquiry, changes, evaluation, evaluationNote, review, reviewedAt, history}` — evaluation is live until closed, then the snapshot taken at closing; `review` is the measurement taken automatically once `reviewOn` has passed |
| POST | `/admin/intel/decisions` | `DecisionInput` → `201 {id}`, status `PROPOSED` |
| PUT | `/admin/intel/decisions/{id}` | `DecisionInput` → `204`. `403 OWNER_ONLY` past `PROPOSED` for an Analyst; `409 DECISION_FINAL` once closed or rejected |
| POST | `/admin/intel/decisions/{id}/transition` | `{action, on?, reviewOn?, verdict?, note?}` → `204`. `approve`/`reject`/`close` are Owner only; `close` requires `verdict` and freezes the evaluation; `409 INVALID_TRANSITION` out of order |
| GET | `/admin/intel/changes?kind=&experiments=` | `{items:[ChangeRow], kinds}` |
| GET | `/admin/intel/changes/{id}` | `{change, decision, evaluation (live), frozen, history}` |
| POST | `/admin/intel/changes` | `ChangeInput` → `201 {id}` |
| PUT | `/admin/intel/changes/{id}` | `ChangeInput` → `204` |
| POST | `/admin/intel/changes/{id}/conclude` | `{result?, sideEffects?, recommendation?, verdict?, freezeEvaluation}` → `204` |

```jsonc
// DecisionInput
{ "title": "…", "area": "speaking",        // an investigator section, or "general"
  "problem": "…", "action": "…", "evidence": "…", "hypothesis": "…", "assignee": "…",
  "expectedOutcome": "…", "inquiryId": "…", "segment": "level:B1",
  "baselineFrom": "2026-10-05", "baselineTo": "2026-11-02",
  "metrics": [{"key": "speaking.abandonment_rate", "direction": "down", "target": 0.2}],   // ≤ 8, keys from /definitions
  "reviewOn": "2026-11-17" }
// ChangeInput
{ "title": "…", "kind": "translation",     // content|translation|speaking|notifications|scheduling|ai_feedback|performance|ux|other
  "isExperiment": true, "description": "…", "shippedOn": "2026-11-01", "problem": "…", "hypothesis": "…",
  "version": "1.4.0", "segment": "level:B1", "comparisonSegment": "level:A2", "decisionId": "…",
  "metrics": [MetricTarget], "windowDays": 14 }
// Evaluation — arithmetic only; the verdict is written by a person
{ "population": "…", "populationSize": 49, "before": {"from","to","days"}, "after": {"from","to","days"},
  "afterComplete": false, "comparisonPopulation": null,
  "targeted": [{"key","label","format","direction","target","before","beforeSample","after","afterSample",
                "change","relativeChange","outcome",   // improved|worsened|flat|insufficient|unknown
                "targetMet","comparisonBefore","comparisonAfter","comparisonSample","netOfComparison"}],
  "guardrails": [MeasuredMetric], "overlappingChanges": [{"id","title","kind","shippedOn"}],
  "cautions": ["…"], "summary": "…" }
```

### WordOS AI (ADR-133)

| Method | Path | Response |
|---|---|---|
| GET | `/admin/intel/ai/conversations?q=&archived=` | the caller's own: `{items:[{id, title, archived, createdAt, updatedAt}]}` — `q` matches titles and message text |
| GET | `/admin/intel/ai/conversations/{id}` | `{conversation, messages:[AiMessage]}` — `404` for someone else's |
| PATCH | `/admin/intel/ai/conversations/{id}` | `{title?, archived?}` → `204` |
| DELETE | `/admin/intel/ai/conversations/{id}` | `204`; investigations saved from it remain |
| POST | `/admin/intel/ai/messages` | `{text, conversationId?}` → `{conversation:{id,title}, user:AiMessage, reply:AiMessage}`; no id starts a conversation (rate-limited as expensive) |
| POST | `/admin/intel/ai/conversations/{id}/regenerate` | answers the last question again → `{reply}`; an answer saved as an investigation is kept |
| POST | `/admin/intel/ai/messages/{id}/investigation` | saves an answer as an investigation (section `chat`) → `{id}` |

```jsonc
// AiMessage
{ "id": "…", "role": "assistant", "content": "markdown", "failed": false, "createdAt": "…", "inquiryId": null,
  "sources": [{"tool": "skill", "args": "{\"skill\":\"reading\"}", "why": "…",
               "meta": {"from": "2026-10-05", "to": "2026-11-03", "learners": 49, "sample": "18 تمرينًا"},
               "cached": false, "error": null, "at": "…"}],
  "attachments": [{"id": "r0c0t", "kind": "table|chart|users", "title": "…", "columns": [], "rows": [[]], "chart": ChartSpec, "users": [UserRow]}] }
```

The AI service's `POST /ai/admin/agent` (token-guarded) takes
`{message, conversation:[{role,text,data?}], steps:[{calls:[{tool,args_json,why}], results:[string]}], tools, dictionary, today, must_answer}`
and returns `{action: "tools"|"answer", calls, answer, attachments, title, prompt_version, model, tokens}`.
Its model is Groq `openai/gpt-oss-120b` on the free tier (ADR-134). When that
quota is used up, or Groq is unreachable, the step is written by Gemini and the
response carries `fallback: "quota"|"unavailable"` (null when Groq answered);
the backend starts the stored answer with a notice saying so. Only with
`AGENT_FALLBACK=none` does it answer **429** `{"error": {"code": "AI_RATE_LIMITED", "message", "retry_after_seconds"}}`,
and the backend then stores a failed reply saying roughly when to ask again.

Windows: a decision's baseline is its `baselineFrom..baselineTo`, clipped to
end the day before `implementedOn`, or the `EvaluationWindowDays` before it;
its "after" runs from `implementedOn` to `reviewOn` (or the baseline's length).
A change measures `windowDays` on each side of `shippedOn`. While "after" is
incomplete, additive counts are scaled to the baseline's length.


## Weekly reports (ADR-149)

All learner routes require the caller's token. Another learner's report returns 404.

| Method | Path | Result |
|---|---|---|
| GET | /api/hub?timeZone=Asia%2FKolkata | Saves the phone's timezone when changed. Adds nullable unreadWeeklyReportId for the newest report. |
| GET | /api/weekly-reports | reports, newest first. Each row carries id, weekStart, weekEnd, learningDays, totalWordsActivated and viewedAt. |
| GET | /api/weekly-reports/{id} | id, weekStart, weekEnd, generatedAt, viewedAt, snapshot. No side effects. |
| POST | /api/weekly-reports/{id}/view | Empty body. Returns 204 on both first and repeated acknowledgements. |
| GET | /api/admin/weekly-reports?weekEnd=2026-12-18 | Owner only. Omit the inclusive end date to aggregate all weeks. |

Snapshot v1 contains version, timeZone, from, until, stats, goalDays, goalMet, changes
and message. Dates are ISO local dates. Instant bounds are UTC, with until excluded.
Stats contains added, practiced, completedAllSkills, activated, active, learningDays,
sessions, practice, skillsCompleted, durationMs, learnedDates, missions,
missionsCompleted, missionRate, skills and review. Each skill has skill, attempts,
firstAttempts, firstAttemptAccuracy, overallAccuracy and retryRate. Review has words,
correct, incorrect, firstAttemptAccuracy and overallAccuracy. Fractions are nullable.
Each change has metric, current, previous and direction (UP, DOWN or SAME). Skill
changes are first-attempt accuracies in whole percentage points. Other values are counts.
Message is one of GOAL, ACTIVATED, PRACTICED, ADDED, LEARNED or START.
