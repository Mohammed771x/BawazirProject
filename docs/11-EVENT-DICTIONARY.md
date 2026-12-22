# WordOS — Event Dictionary

> What every analytics event means, who writes it, when, and what it carries
> (ADR-143). The admin site prints the same list from the code
> (Settings → قاموس المقاييس والأحداث). When an event changes, change
> `AnalyticsEventNames`, `EventDictionary.cs` and this file together.

## 1. The rules

1. **An event records something that happened**, not something drawn. Nothing
   is sent from a `build` method, and opening a screen never records practice.
2. **The server owns outcomes.** The phone reports what only it can see. A phone
   that sends `skill_passed`, `word_activated`, `review_completed` or any other
   server event is refused (`rejected` in the receipt).
3. **A server event is written in the transaction of the change it reports.**
   Both are saved or neither is.
4. **One event, one row.** `EventId` is unique in the database (§4).
5. **The app and learning are counted apart** (§3). Opening the app never
   creates a learning session.

## 2. The event schema

One table, `analytics_events`. Column names predate this document and were kept,
so that the running API and the new one can share the table during a deploy.

| Field | Column | Notes |
|---|---|---|
| `event_id` | `EventId` | UUID, unique |
| `event_name` | `Name` | `snake_case`, closed list |
| `user_id` | `UserId` | foreign key, required |
| `session_id` | `AppSessionId` | the **application** session |
| `learning_session_id` | `SessionId` | the exercise or weekly review |
| `word_id` | `WordId` | where one applies |
| `skill_name` | `Skill` | one of five |
| `attempt_number` | `Attempt` | from 1; what it counts is in §5 |
| `timestamp` | `OccurredAt` | when it happened; `ReceivedAt` is when it was stored |
| `platform` | `Platform` | `android`, `iOS`, `web` |
| `app_version` | `AppVersion` | the version in `pubspec.yaml`. Builds up to 1.3.5 all said `dev` |
| `event_source` | `Source` | `Client` or `Server` |
| `event_properties` | `PropsJson` | flat flags and counts, ≤ 2 KB, never text a learner typed |

Also `Result` (`pass`, `fail`, `ok`, `error`), `DurationMs`, `ContentLevel`, `Screen`.

Server events get `session_id`, `app_version` and `platform` from the request
headers `X-WordOS-Session`, `X-WordOS-Version` and `X-WordOS-Platform`. Builds
without them leave the fields empty.

## 3. Two kinds of session

| | Application session | Learning session |
|---|---|---|
| **Is** | a visit to the app | an exercise or weekly review in which something was answered |
| **Starts** | first activity after a silence of the timeout | the **first answer** |
| **Ends** | after `SessionTimeoutMinutes` with no activity | completed, abandoned, or replaced by a new one |
| **Id** | `AppSessionId` | `SessionId` |
| **Counted by** | `AppUsage.Of` | `learning_session_started` events |

**The one timeout** is `AdminIntel:SessionTimeoutMinutes` (30). The server sends
it to the phone in the reply to every batch. The admin area cuts history by it,
and a learning session's duration leaves out gaps as long as it.

`AbandonAfterHours` (24) is not a session timeout. An unfinished exercise can be
resumed the next day, and this is when the admin area stops expecting that.

**Free practice** gets the same events with `practice: true`, and every learning
figure leaves it out.

## 4. How duplicates are prevented

| Source of a repeat | What stops it |
|---|---|
| Network retry, the same batch sent again | the phone's `eventId`, unique index |
| Two copies of one answer at once | the id is derived from session + question + attempt. The second is refused **with everything it changed**, and answered `409 ITEM_NOT_CURRENT` |
| Completing twice | row lock (ADR-137), and ids derived from session + word |
| A word activated twice | id derived from the word |
| The app regaining focus | only a background followed by a foreground is an open |
| Old builds that repeat opens | dropped at ingest, and left out when history is read |
| Two accounts on one phone | the queue is emptied at sign-out |

Derived ids are `md5("name:subject…")` read as a UUID (`AnalyticsEventId.From`).
PostgreSQL computes the same value with `md5(key)::uuid`.

## 5. Events

### Written by the phone

| Event | When | Carries |
|---|---|---|
| `app_open` | the app arrives in the foreground: started, or back from the background. Not when it regains focus after the notification shade, a dialog or the app switcher | `cold` |
| `app_background` | the app leaves the screen | duration on screen |
| `session_start` | an application session begins. Once per `session_id` | |
| `session_end` | sent when the **next** session starts, timed at the last activity of the one that ended. If the learner never returns it never arrives, and the session is read as ended once the timeout passes | duration |
| `screen_left` | a lesson screen closed | time with the app in front (`foregroundOnly`) |
| `exercise_exited` | left a lesson before its end | `answered`, `remaining` |
| `translation_opened` | tapped a word in a passage | the word |
| `audio_played`, `audio_replayed`, `audio_paused`, `audio_completed` | the control was used, or the clip ended | |
| `hint_used` | asked for a spelling hint | `step` |
| `feedback_viewed` | moved on from Writing feedback | time it was read |
| `notification_opened` | tapped a notification. From 1.5.0 the server writes it, from the phone's report; earlier builds send it themselves and cannot say which | `notificationId`, `type` |
| `api_error` | a request failed as the learner saw it | code, route without ids |
| `screen_viewed`, `empty_state_shown` | reserved; nothing sends them | |

### Written by the server: learning

| Event | When | Attempt counts | Id derived from |
|---|---|---|---|
| `word_added` | a word is saved | | word |
| `practice_started` | an exercise's content is built and handed over. Resuming it is not a second one | | session |
| `learning_session_started` | the first answer in an exercise or review | | session |
| `skill_attempt_submitted` | an answer is judged, at any skill | tries at **this question** (a Speaking turn's number) | session + question + attempt |
| `skill_evaluation_failed` | Writing or Speaking evaluation returned a fallback or hit capacity | pending question attempt if applicable | one failed evaluation call |
| `skill_retry_started` | an exercise opens on a word already judged at this skill | the attempt now beginning, at **this skill** | session + word |
| `skill_passed` | the word passes the skill | tries at **this skill** | session + word |
| `skill_failed` | the word's attempt at the skill fails and it is rescheduled | tries at **this skill** | session + word |
| `learning_session_ended` | completed, abandoned or replaced (`outcome`) | | session |
| `review_completed` | a weekly review is finished (not practice) | | review |
| `word_activated` | the word's state becomes Active | | word |

**A wrong answer is not `skill_failed`.** It is `skill_attempt_submitted` with
`Result = fail`, and the question comes back in the same exercise. The skill is
decided once per word, when the exercise ends.

### Written by the server: detail

`writing_evaluated`, `speaking_turn`, `speaking_word_evaluated` (why a judgement
went the way it did), `review_answered`, `session_abandoned` (an exercise left,
answered in or not; written before its row is deleted), `ai_call`,
`reminders_planned` (builds before 1.5.0),
`notifications_turned_off`, `notifications_turned_on` (`where`: `app` or `system`, and
the last notification received).

The life of each notification is in `notification_logs` and `notification_events`, not
here (ADR-147).

### Exercise dimensions (ADR-150)

- `practice_started` records the session ID as `exerciseId`, the first `itemType`,
  `exerciseTemplate`, target count, practice flag and the assessed or chosen
  `studentLevel` at opening. Spelling borrows Reading when needed.
- `skill_attempt_submitted` retains the server answer ID, learner, session, skill,
  word where applicable, ordinal, result, elapsed milliseconds, app version and
  timestamp. Its properties add `exerciseId`, `itemId` for item exercises,
  `itemType`, `exerciseTemplate` and `evaluationVersion`. Reading and Listening
  use the content prompt, Writing the task key and Spelling the input and clue.
  Rule checks use `answer-key-v1`. AI decisions carry prompt version and model
  when reported. Missing attribution is `UNKNOWN`.
- Conversation turns are unscored and supply timings. The session's
  `speaking_word_evaluated` rows supply outcomes, evaluator and `evaluationFailed`.
  One `skill_evaluation_failed` event records the failed call and reason
  (`capacity` or `fallback`), even for a conversation with several words.
  It carries no pass/fail result. These dimensions contain no learner text.

### Renamed

`app_opened` → `app_open`, `app_backgrounded` → `app_background`,
`answer_submitted` → `skill_attempt_submitted`. Installed builds still send the
old names, and the server stores the new ones.

### The Daily Mission (ADR-145, ADR-146)

None of these is an official result, and no figure about the five skills reads them. All
are the server's except `daily_mission_viewed`, which is the phone's: the screen was opened.
Each carries `missionId`.

| Event | When | Once per |
|---|---|---|
| `daily_mission_generated` | a day's mission is made | mission |
| `daily_mission_started` | the first thing in it is begun | mission |
| `daily_mission_item_completed` | a duty was judged, a word reviewed, or the film watched (`item`) | item |
| `daily_mission_completed` | everything in it is done | mission |
| `daily_mission_abandoned` | begun, and the day ended first. Written when the next day is opened | mission |
| `vocabulary_reinforcement_words_selected` | difficult words are chosen; `avoidedRecent` counts those in cooldown | mission |
| `vocabulary_reinforcement_option_selected` | a way of reviewing is chosen (`mode`) | each change of mode |
| `vocabulary_reinforcement_word_presented` | a word is really shown: asked, in the text, or said in the film | mission + word + source |
| `vocabulary_reinforcement_word_reviewed` | it is answered, or the passage finished | mission + word + source |
| `vocabulary_reinforcement_completed` | the chosen activity is finished | mission + source |
| `supplemental_review_started` / `_completed` / `_abandoned` | a round of questions | round |
| `supplemental_review_item_answered` | an answer, after the film too (`source`, `question`) | round + question + attempt |
| `weekly_film_generated` | the film is written and voiced | film |
| `weekly_film_viewed` / `weekly_film_completed` | opened; played to its end | film |
| `weekly_film_review_started` / `_completed` | the questions after it | round |

A round also opens a `learning_session_started` with `practice: true`, which every learning
figure leaves out.

### Rewards (ADR-151)

| Event | When | Props |
|---|---|---|
| `achievement_unlocked` | an achievement is credited | `key`, `backfill` |
| `shield_upgraded` | a shield is reached | `key`, `backfill` |
| `avatar_evolved` | an avatar stage is reached | `key`, `backfill` |

Written by the server, once per learner and key. `backfill` marks what was earned before
the learner first met the system. They follow learning and are not learning: no skill,
learning day, streak or session figure reads them.

## 6. Where each figure comes from

| Figure | Counted from |
|---|---|
| App opens, app sessions, App Time | `AppUsage` over the event log |
| Learning sessions, active learners | `learning_session_started`, practice left out |
| Exercises opened | `practice_started`, practice left out |
| Learning time | `screen_left` without background time, else the server's active duration, else the wall clock of one finished within the cap |
| Words added, passed, failed, activated | `words` and `word_events`, the source of truth. The events are checked against them |
| Learning days, streaks | an exercise, review or practice completed and answered in, or a film watched to its end. `IntelDataset.LearningDaysOf`, and the learner's own page (ADR-148) |
| Accuracy, retries | `AnswerFigures`, over `session_items`: the admin site and the learner's page |
| XP, achievements, shields, avatar | `xp_transactions`, `user_achievements`, `reward_steps`, by when it was earned |
| Funnels, conversion, drop-off, cohorts | `IntelFunnel` ([`13-LEARNING-FUNNEL.md`](13-LEARNING-FUNNEL.md)) |

The formulas are in `IntelMeasures.cs`. The checks are in
`EventValidation.cs`, at `GET /api/admin/intel/validation` and in
Settings → التحقق من الأحداث.

## Weekly report analytics (ADR-149)

The owner endpoint `GET /api/admin/weekly-reports` reads durable receipts. Each
report contributes once. There is no additional mobile analytics event on rendering.

| Field | Definition |
|---|---|
| generated, viewed, viewRate | Saved reports, reports with viewed_at, and viewed / generated |
| goalsCompleted, goalCompletionRate | Frozen goal met, and goalsCompleted / generated |
| returnWindowDays, returnEligible, returned, returnRate | Reports viewed for at least the full window, with a subsequent app_open in that window in a different visit when a visit ID was recorded. Rate is returned / returnEligible |

Empty denominators are null. The return window defaults to seven days.
