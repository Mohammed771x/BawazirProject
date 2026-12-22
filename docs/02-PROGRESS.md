# WordOS — Progress Ledger

> **2026-11-11 — QA prompt handoff prepared (documentation only).**
> `docs/qa-prompts/README.md` indexes twelve Arabic specialty prompts and a
> final evidence-review prompt, with shared execution rules, a report template,
> project context and a source inventory. Includes the `alreadyAdded` lookup change
> (reconciled with `d365f09`, committed during preparation), recent audio/tour
> regressions, proposed 100/300/500 user measurement scenarios, and Render/Neon Free monthly-usage analysis. The owner requested
> neutral verification: passing is a valid outcome, no invented defects, and no
> capacity claims without measurement. Source review was targeted, not a complete
> line-by-line audit. No application tests or production load were run, no billing
> dashboard was inspected, and no runtime code or hosting settings were changed.

> **The live state of the project.** Update this at the end of every working session.
> A new session should read `CLAUDE.md` → this file → then start at "Next up".

**Last updated:** 2026-12-22 (1.5.0 merged — ADR-147 to ADR-151)

> **2026-12-22 — Version 1.5.0: everything is merged. Deployed the same day.**
> Notifications (ADR-147), progress (ADR-148), weekly reports (ADR-149), skill difficulty
> (ADR-150) and rewards (ADR-151), on top of the Daily Mission. App **1.5.0+11**. Their own
> entries below were written before the merge: where one says "not committed", this replaces it.
> `demo/weekly-film` stays separate, and the film stays off.
> - **Migrations, in order:** `SmartNotifications`, `StudentWeeklyGoal`, `WeeklyReports`,
>   `Gamification`. All additive. Up, down and up on a copy of `wordos_dev`: users, words,
>   skill states, sessions and events unchanged.
> - **Tests on the merged code.** Domain 314; API 715 passed, 3 skipped (the Wiktionary
>   data); Flutter 750; AI service; `flutter analyze`; admin build.
> - **What changes for what was already there.** The same database read by the deployed code
>   and by this one gives the same admin figures, except: overall accuracy falls, most in
>   Reading and Listening, because closed questions are no longer counted as right (ADR-148);
>   and the Notifications page is new, with the old reminders kept in a section of it. The
>   installed 1.4.0 app loses no field it reads.
> - **Load, on this Mac:** 150 learners at once, 4,800 requests, none failed, 338 a second.
>   A learner's first `/journey` and `/progress` are the slow ones, up to 5.5 s (p95) in that
>   burst. No reward was given twice.
> - **Security.** Another learner's report is 404; the new admin routes refuse a learner and
>   a signed-out caller; forged reward events are refused; deleting an account clears every
>   new table. Two packages with published advisories were updated: `react-router` (admin
>   site) and `Microsoft.Bcl.Cryptography` (pinned to 10.0.16).
> - **Devices.** Android emulator: 1.4.0 upgraded in place, and a fresh install. iPhone 17
>   simulator. On both, one new learner went from registration through the five skills to an
>   Active word with the real models (`five_skills_test`).
>   On Android the 20:00 reminder arrived with the app closed, and a tap opened its exercise.
>   The release APK builds and calls the production address.
> - **Fixed in the merge:** Settings offered notifications about the weekly film while the film
>   is off (the server now says `weeklyFilmAvailable`); the weekly report showed a green "+0" when no word had become
>   Active; and the device test tapped a tile hidden under the tab bar, now the hub is longer.
> - **Not tried:** a physical phone, Android 13–15, production.
>
> **Next:**
> 1. Done 2026-12-22: the owner applied the four migrations on Neon (63 users, 1,511 words,
>    unchanged; every grant ok).
> 2. Done 2026-12-22: `cf00782` live on Render about 90 seconds after the push. Checked from
>    outside only: health and database, that the new routes ask for a sign-in, and that the
>    admin site is the new one. Not seen signed in yet.
> 3. The owner tries `~/Desktop/WordOS.apk` (1.5.0+11, Android arm64). It installs and opens at
>    the sign-in screen on the Android emulator. No iPhone build of 1.5.0 has been released.
> 4. The owner judges the point values and shield requirements, which are a first guess.

> **2026-12-22 — Rewards: XP, achievements, shields and the avatar (ADR-151).**
> On branch `feature/gamification`, in `.claude/worktrees/gamification`, waiting for the
> owner's OK. It sits on a copy of the uncommitted progress branch (ADR-148 to ADR-150).
> - **What it is.** رحلتي in the app, a card on the hub and on تقدمي, celebrations, and an
>   admin page, المكافآت والإنجازات, with figures, achievements, ranks, switches and values.
> - **Verified.** API suite 692 passed and 3 skipped (the Wiktionary data), domain 274,
>   Flutter 750, `flutter analyze` and the admin build. The migration up, down and up on a
>   copy of `wordos_dev`, with words and skill states unchanged. On the iPhone 17 simulator
>   against the real API, in Arabic, dark and light: first celebration, page, hub card,
>   points pill, new badges. In the admin site against the same API: shields off and on, an
>   achievement off and on, a new one earned at once, a wrong value refused.
> - **For those simulator checks the learning was written into the copy with SQL**, not done
>   in a lesson. The API tests do go through real lessons.
> - **Not tried:** Android, a physical phone, a shield or stage upgrade on a device (tests
>   and drawings only), English on a device.
> - **Also fixed.** `WeeklyReportTests` (ADR-149) registered its learners after moving the
>   clock, so the tokens were dated ahead and refused. The same fix is needed on that branch.
>
> **Next:** merge with `claude/student-progress-deca2f` and `feature/smart-notifications`,
> then the owner applies the migrations with `backend/migrate-neon.sh`, then push, then
> release the app.

> **2026-12-21 — Task 09, skill difficulty (ADR-150).**
> Owner and Analyst dashboard at `/admin/difficulty`, with activity and attempt
> denominators, exercise diagnosis, filters, configurable thresholds, ranking and
> separate counts of technical evaluation failures. Uses the unified event log.
> No new schema or change to the learner's schedule. Historical attribution can be unknown.
> API and admin builds passed. Ran 8 difficulty, 4 weekly report and 12 funnel tests
> in process, checked configuration binding, and rendered the admin page with
> controlled server output and mock filters. Socket restrictions blocked VSTest
> and PostgreSQL integration checks. Run the HTTP/DB suite in a test environment
> before release. Initial response baselines need calibration. No deployment.

> **2026-12-21 — Task 07, weekly reports (ADR-149).**
> Built on the existing uncommitted progress page in `claude/student-progress-deca2f`.
> Closed weeks, immutable snapshot and first-view receipt, weekly goal, comparisons,
> Arabic and English report history, hub notice and owner analytics. Film work deferred.
> The worker runs in the API. See the weekly report section of the deployment guide.
>
> Verified the backend build, four report rules tests, SQL translation for 16 commands,
> EF migration scripts in both directions, no pending EF model changes, Dart analysis
> and 56 Flutter checks across reports, progress, review, review practice and reminders.
> Used in-process runners because the environment blocks local sockets. The PostgreSQL
> integration test compiled but could not run here. No database changes or deployment.
> Before release run the PostgreSQL test, reconcile the progress and notification branches
> below, preserve migration order (StudentWeeklyGoal, WeeklyReports) and grant access.

> **2026-12-21 — The learner's own progress page (ADR-148).**
> On branch `claude/student-progress-deca2f`, waiting for the owner's OK.
> - **What it is.** A fourth tab, تقدمي: words, this week and the streak, the five skills,
>   the word journey, the weeks, achievements. `GET /api/progress`, `PUT /api/progress/goal`.
> - **Also changed.** The admin's overall accuracy counted closed questions as right. It is
>   corrected, and falls on deploy (Reading locally: 87% to 37%).
> - **Verified.** Domain, API and Flutter suites. The migration up, down and up on a copy of
>   `wordos_dev`. On the iPhone 17 simulator against the real API, in Arabic, light and dark:
>   an exercise finished there moved the page.
> - **Not tried:** Android, a physical phone, a live lesson with AI content, or English on a
>   device (widget tests only).
>
> **Next:**
> 1. Merge with `feature/smart-notifications` (ADR-147). Both add a migration, so whichever
>    lands second regenerates its migration and `WordOsDbContextModelSnapshot`. The app
>    version is settled at that merge.
> 2. The owner applies the migration(s) on Neon, then push `main`, then release the app.

**Last updated:** 2026-12-21 (notifications — ADR-147)

> **2026-12-21 — Notifications (ADR-147).** On branch `feature/smart-notifications`, in
> the worktree `.claude/worktrees/notifications`. **Not committed, not deployed.** App
> **1.5.0+11**.
> - **What it is.** The server plans a week for each learner, at their chosen time and in
>   their language, and the phone raises it and reports back. Eight situations, each
>   opening its own screen. Every notification has a row, and the practice that follows
>   it is recorded against it. Settings has the learner's choices; the admin page has the
>   figures, the sentences and the limits.
> - **Migration:** `SmartNotifications`, additive.
> - **Verified.** See the end of ADR-147 for tests. The migration up, down and up on a copy
>   of `wordos_dev`. On the Android 17 emulator against the local API, end to end:
>   the notification fired with the app closed, the tap opened the exercise and the
>   mission, and sent, delivered, opened, started and completed were all recorded and
>   shown in the admin site. On the iPhone 17 simulator: fired with the app closed, opened
>   the right screen, delivered and opened recorded. Android raises them about two minutes
>   late, as inexact alarms are.
> - **Not tried:** a physical phone, Android 13–15, or a day with the film on
>   outside the API tests.
>
> **Next:**
> 1. The owner approves the commit.
> 2. The owner applies `SmartNotifications` on Neon (`backend/migrate-neon.sh`), then push `main`.
> 3. Release app 1.5.0. Until a phone updates it keeps the old two reminders.
> 4. After two weeks, read الإشعارات and keep the kinds that lead to practice.


> **2026-12-19 — The Daily Mission and the weekly film (ADR-145, ADR-146).**
> On branch `feature/daily-mission`, in the worktree `.claude/worktrees/weekly-film`.
> **Pushed to `main` 2026-12-19**, after the migration. App 1.4.0 is a tester build only. The demo and exhibition build are kept on `demo/weekly-film`.
> - **What it is.** One screen with the learner's day: duties, or difficult words three
>   ways, or Friday's film and its questions. An admin page, المهمة اليومية, with its
>   figures and its settings.
> - **Verified.** New tests in every project, one of which compares everything the
>   pipeline knows before and after. The migration up, down and up on a copy of
>   `wordos_dev`. On the iPhone simulator against the real models: a duties day, a
>   reinforcement day (10 of 10 words in both passages) and a film to its end.
> - **Not tried:** a physical phone, Android, or many films at once.
>
> - **The film ships switched off** (owner, 2026-12-19: not ready yet). Friday is then
>   an ordinary day. The admin site's `filmEnabled` turns it on without a deploy.
> - **Tester build 1.4.0+10** (`WORDOS_FILM_PREVIEW=true`): a hub card, marked as a
>   preview, plays the recorded demo film from `assets/film_preview.json`. Other builds
>   do not show it. Played to its end on the Android emulator in a mock build.
>
> **Next:**
> 1. Done 2026-12-19: the owner applied `DailyMission` on Neon (63 users, 1,511 words, unchanged).
> 2. Done 2026-12-19: `08d248e` live on Render about 70 seconds after the push. Checked
>    from outside only: health, the admin site, and that the new routes ask for a sign-in.
> 3. The owner gives `~/Desktop/WordOS-1.4.0.apk` to a friend to try. A signed-in mission
>    on production has not been seen yet.
> 4. When the film is wanted, switch it on and read المهمة اليومية after the first Friday.

> **2026-12-19 — The learning funnel (ADR-144).**
> **Deployed 2026-12-19** with ADR-143 (`fba6a7b`): API and admin site. No app change.
> - **What it is.** A new admin page, قمع التعلم: students from registration to the
>   first Active word, words from being added to Active, the step that loses the
>   most of each, why, how long each step takes, and the same by platform, version,
>   level, activity, skill and registration week. Reference:
>   `docs/13-LEARNING-FUNNEL.md`.
> - **What it replaced.** The Overview's eight-stage funnel, now the same six.
> - **Verified:** 13 tests with figures worked out by hand, including the brief's
>   100 → 80 → 60 → 45 → 25 → 12. On a copy of `wordos_dev`, every stage matched
>   separate SQL. Checked in the browser on desktop and phone widths.
>
> **Next:** read the page on production, signed in as the Owner. The local data is
> test accounts and says nothing about real learners.

> **2026-12-19 — Analytics events fixed and standardised (ADR-143).**
> **Deployed 2026-12-19:** `StandardAnalyticsEvents` applied on Neon by the owner,
> then `fba6a7b` live on Render two minutes after the push. Checked from outside
> only: health, the admin site, and that the new routes ask for a sign-in. The app
> half is in the repository and waits for the next release, by the owner's choice.
> - **The cause of the inflated opens.** The app counted every return of *focus*
>   as an open, and each one asked for the notification permission again. On
>   Android, once refused, asking brings the focus back, so it repeated.
>   Reproduced on an emulator (10 shades → 10 opens) and gone (→ 0).
> - **What changed.** A unique `EventId` on every event; learning outcomes written
>   by the server only; application and learning sessions separate, with one
>   timeout; every admin page on the same definitions; a validation report in
>   Settings. Reference: `docs/11-EVENT-DICTIONARY.md`. Before and after:
>   `docs/12-TRACKING-VALIDATION-REPORT.md`.
> - **Verified:** API, Domain and Flutter suites, `flutter analyze`, the admin
>   build, the migration up, down and up on a copy of `wordos_dev`, and the fixed
>   app on an Android 17 emulator. Not tried on Android 13–15 or on an iPhone.
>
> **Next:**
> 1. Release the app when there are other changes to ship: the loop runs on each
>    phone until it updates.
> 2. Read Settings → التحقق من الأحداث on production, and see whether the fall in
>    learning sessions is real.

> **2026-11-28 — iPhone users asked to sign in again "after two hours" (ADR-142).**
> Local, not committed. App **1.3.5+9**, app-only, with no server change and no migration.
> - **The cause.** Leaving the app sends the App-Time event, and after 15 idle
>   minutes that request refreshes the token at the moment iOS suspends the app.
>   The rotated pair could be lost, and the old token replayed hours later was
>   revoked (`REFRESH_REUSED`). There were also three more ways to see the sign-in form:
>   - the Keychain class could not save while the phone was locked;
>   - an unanswered refresh surfaced as a 401, which `restore()` treated as a sign-out;
>   - any failure at launch showed the sign-in form.
> - **The fix.** iOS keeps the app alive 25 s after it leaves the screen. Keychain
>   items are `first_unlock_this_device`, with migration. An unanswered refresh is
>   retried at once (inside the server's 60 s) and reported as a network error.
>   A stored session that cannot be confirmed waits on the launch screen with a
>   retry, not on the sign-in form.
> - **Verified:** `flutter analyze` clean, `flutter test` all passing (7 new tests).
>   On the simulator against an API with a 1-minute token, three things were checked:
>   - old-class Keychain tokens migrated and stayed signed in;
>   - a refresh reply dropped on leaving the app was recovered;
>   - an offline cold start waited and then recovered.
>
>   **On a real iPhone 16 Pro Max (iOS 26.5).** A 1.3.4 session was stored on
>   the phone, then 1.3.5 was installed over it. 1.3.5 called `GET /api/me → 200`
>   with no sign-in. The test used the local API.
>
> **Next:** ship 1.3.5 to the App Store (and the Play bundle). If a sign-out is
> still reported, raise `WordOs:RefreshReplayGraceSeconds` (configuration).

> **2026-11-16 — Delete account, and a code to confirm the email (ADR-140, ADR-141).**
> Local, not committed. App **1.3.4+8**.
> - **Delete account:** Settings → Account → Delete account asks for the password,
>   then `POST /api/me/delete` removes the `users` row, and the schema's cascade
>   removes everything else, analytics included. Staff accounts are refused.
> - **Email verification:** `WordOs:RequireEmailVerification` (**off**) puts new
>   accounts at onboarding stage `VERIFY_EMAIL`. Brevo sends a six-digit code that
>   lasts 30 minutes, allows five guesses and one resend per minute.
>   `/api/auth/email/verify` and `/resend`. Interests and placement refuse until it
>   is entered.
> - **Migration:** `EmailVerification`, which only adds columns.
> - **Tests:** new `AccountTests.cs` (15) and `test/account_test.dart` (7).
>
> **Next:**
> 1. Apply the migration on Neon.
> 2. Deploy the API.
> 3. Ship 1.3.4.
> 4. Then turn the setting on.
> 5. Update the privacy page's deletion section for Play Console.

> **2026-11-16 — Deployed.** `8172e50` (ADR-137/138/139) is live on Render, with
> Render's database URL now Neon's direct endpoint (the `-pooler` host made the
> first deploy fail; the old version kept serving). APK 1.3.3 (2007) is on the Desktop.

> **2026-11-11 — QA follow-up.** Writing checks the intended sense and retains
> attempts when the meaning evaluator is unavailable. Vocabulary writes reject
> cross-source duplicates under concurrency. Meaning-check rate limits apply
> on the AI branches, with retry headers. Neon transaction-pooler hostnames
> fail startup validation because the session locks require a direct endpoint.
> Android speech services are declared and the small-screen UI fixes passed.
> Local verification: Domain 234, API 590, Flutter 650, Python 243, admin build
> and mobile Chrome focus check, Android emulator TTS. Production read-only
> health probes answered; billing needs a signed-in dashboard. See
> `reports/qa/20261111-0121-d365f09/FOLLOW-UP.md`.

> **2026-11-11 — QA campaign complete: all twelve prompts plus the verdict.** Verdict in
> `reports/qa/20261111-0121-d365f09/FINAL-REPORT.md`: *ready with non-blocking fixes and
> stated risks* for an internal APK pilot. Open, not fixed (the campaign rule):
> **D05-1**, where Writing passes a word used with the wrong meaning
> (`SessionEndpoints.cs:989`, ADR-015 vs spec 08 / MVP Core §32). This needs an owner decision.
> **D01-1**, where the server accepts a duplicate word with the same text and meaning.
> **D06-1..4**, overflow at 320dp, the normal-speed speaker button with no name or size,
> and admin focus on mobile.
> The new QA tests are `Qa/FunctionalQaTests.cs`, whose F06 and F10 fail on purpose and
> prove D01-1, and `mobile/test/qa_ui_matrix_test.dart`. `real_backend_journey_test`'s tap
> helper was fixed so it closes the keyboard first.
> Local proof: 300 active users at p95 ≤ 28 ms, encrypted backup and restore in 8 s.
> Not measured: Render Free and a real device's audio.
> **Before the next release, bump to `1.3.3+7`.** Two synthetic learners (`journey-…`,
> `resume-…@wordos.test`) are in `wordos_dev` from one run that went to `:5199`; delete them on request.

> **2026-11-11 — The QA campaign's eight defects are fixed (ADR-137).** Local, not committed.
> API only, **no migration**, no app change. Advisory locks serialise session complete/abandon,
> refresh-token redemption and weekly-review start/complete. `/auth/refresh` has its own budget
> (300/15 min/IP), sign-in is 100/15 min/IP plus 10/15 min per account, meaning checks have a
> per-learner budget, foreign ids are dropped from events, and a 429 carries `RATE_LIMITED`
> and `Retry-After`. Reports: `reports/qa/20261111-0121-d365f09/`; their tests in
> `backend/tests/*/Qa/` now pass. **Next:** the owner's OK to commit and deploy the API; then
> QA prompts 01, 05, 06, 07, 09, 12 and 13.

> **2026-11-11 — The dictionary search says "Added" (ADR-136).** Committed
> locally, not pushed. `/words/lookup` carries `alreadyAdded` per sense; the add
> screen shows a pill and the tile cannot be tapped. **Needs an API deploy and
> the next APK** — additive, either order works. No migration.
> Also written: `docs/11-SYSTEM-OVERVIEW.md`, the whole system in one file, for
> handing to a reviewer.

> **2026-11-11 — A sentence followed the learner to the next question (ADR-135).**
> Committed locally as `c956a29`, not released — client only, no API change, no migration.
> The phone's voice reports a stopped utterance's ending late, and it was applied
> to the utterance that replaced it; the service then lost a voice it could no
> longer stop. Endings are counted now and a stop always reaches the voice. The
> Listening result uses the same player as the clip (`ListeningPlayer`; pause on a
> word, seek, jump). `analyze` clean, **572** tests green. On the simulator against
> the local stack: `listening_audio_stops_test`, `voice_takeover_probe_test`,
> `five_skills_test` (order corrected to Spelling → Writing, warm-up helper fixed)
> and `gap_holds_test` (normal two-day gap) all pass. **Not checked on an Android
> phone**, which is where it was reported. Sections "opening by themselves" was not
> reproduced on the real backend — see the ADR; needs the learner's account.
> **Next:** the owner's OK to commit, then APK 1.3.3 and a check on Android.
> Tour work committed the same day as `aa2ce72` (1.3.2), not pushed.

> **2026-11-03 — WordOS AI moves to Groq's free tier (ADR-134).** Committed and pushed as `90801ba`; production not verified (2026-11-11).
> At the owner's request the chat no longer spends the paid Gemini key:
> `openai/gpt-oss-120b`, low reasoning, the existing `GROQ_API_KEY`, nothing
> trimmed. Per-minute waits are absorbed (≤ 45 s); when Groq's quota is spent or
> Groq is down, Gemini writes that answer and it says so on top (checked live:
> all nine brief scenarios answered through the fallback, 2–6 s each). **The free tier's daily ceiling is 200 000 tokens** (~15 data
> questions); the model-choice lab used all of 2026-11-03's. Render needs
> `GROQ_API_KEY` on the service before this ships.

> **2026-11-03 — WordOS AI (ADR-133).** Committed and pushed as `90801ba`; whether
> `AiConversations` is on Neon and `GROQ_API_KEY` on Render is unverified (2026-11-11). The investigator becomes a
> conversation at `/admin/ai`: no section to pick, the model names read-only
> tools the backend runs (13 of them), keeps the thread, reuses fresh results,
> shows the sources of every answer, saves an answer as an investigation or
> opens a pre-filled proposal. Learner names go to the screen, never to the
> model. Migration `AiConversations` (additive, grants inside). API **539**
> green, AI-service agent tests green; checked against the real model:
> numbers, a "why" analysis, "and B1?", an idea with no query, unrecorded data
> refused, a decision's result read from its evaluation.

> **2026-11-03 — WordOS Admin: Decide → Implement → Measure (ADR-132).**
> **Deployed 2026-11-03:** migrations `ProductDecisions` and
> `DecisionReviewSnapshot` applied to Neon as `wordos_migrator`, then `8e6f1c2`
> pushed; Render served it ~80 s later (new admin routes answer 401, `/admin/`
> carries the new pages). Still to check signed in as the Owner: propose a
> decision at `/admin/decisions` and open it — that touches the new tables. The second admin brief, audited first: `docs/10-ADMIN-INTELLIGENCE-AUDIT.md`
> maps every page and requirement to what existed (most of it, ADR-125), what was
> added, and what is still open. Added: **Decision Log** (`/admin/decisions` —
> proposal → Owner approval → implemented → review date → verdict, live
> evaluation frozen at closing, history from the audit trail); **Experiments &
> Changes** (`/admin/changes` — one log, before/after per change, comparison
> segment with difference-in-differences, overlapping changes named);
> **Notifications** (`/admin/notifications` — planned → opened → lesson →
> completed; the server now records `reminders_planned` when a phone fetches its
> list); **metric and event dictionary** in Settings, printed from
> `IntelMeasures`, the only metrics a decision may name; **investigator threads**
> (follow-ups inherit section and filters, a `discussion` mode that reads no
> data, follow-up dates, re-run, prior decisions sent to the model,
> `admin-insight-v2`, "turn into a decision"). Migration `ProductDecisions`
> (additive) applied locally. API **528** tests green; AI-service insight tests
> green; `admin-web` build clean; walked through in the browser against the
> local API and real model. Local test data left in `wordos_dev`: one decision
> ("تقصير أول محادثة في Speaking") and two investigations.
> Same day, at the owner's request: the 80 % comprehension threshold dropped;
> User 360 days open on click; decisions are measured automatically once their
> review date passes (sidebar badges for those and for due follow-ups); each
> skill page compares results by content version. API **530** green.
> **To ship:** apply `ProductDecisions` and `DecisionReviewSnapshot` with
> `wordos_migrator`, deploy API and AI service together (the prompt version
> changed). Only open admin item: the phone sending a reminder's kind — an app
> change, left out on purpose.

> **2026-10-08 — APK 1.3.2 (versionCode 2006, arm64-v8a)** built against
> `https://wordos-api.onrender.com/api` with the guided tour and the microphone fix, and
> handed over as `~/Desktop/WordOS-1.3.2.apk`. Client only — no API change, nothing to
> deploy first. Committed 2026-11-11 with the guided tour.

> **2026-10-08 — Guided tour (ADR-128).** Not deployed; client only, no API change.
> A Masar-style spotlight tutorial without the robot: placement says it is required and
> not final (lower it in Settings), each question kind is pointed at once (the
> microphone in a circle), and the hub, My Words, a word, Add word, Settings and the
> first session of each skill each explain themselves once. Settings → Help → Replay
> the app tour. Engine `mobile/lib/core/tour/`, script
> `mobile/lib/features/tour/app_tours.dart`, tests `mobile/test/guided_tour_test.dart`.
> Flutter `analyze` clean, **561** tests green. Checked by eye in a web build against
> the mock; **not yet run on a phone** — do that before the next APK.
> Same day: the placement passage and question now keep English left-to-right (the full
> stop had moved to the front of each line in Arabic), and the app's mock gives a new
> sign-up one word due in every skill (`MockEngine.openEverySkillForNewAccounts`; tests
> keep it off) so a demo can open all five sessions straight after placement.
> Then, from the simulator: the speaking question's tour and the microphone permission
> prompts came up together, the ten-second recogniser timeout ran out, and the question
> said "this device cannot listen" for the rest of the run. Now the microphone is asked
> for only after the tour (`AppTour.whenIdle`), a "no" or a timeout is never cached
> (both recognisers), the question re-checks when the app returns to the foreground,
> and both the placement field and the Speaking session offer "Use voice" to ask
> again. `test/microphone_after_tour_test.dart`; **563** tests green.
> Then every *phase* of a skill explains itself the first time it appears, at the owner's
> request: Reading's passage (tap a word, the session's words, "finished reading") and
> its questions (choose then Check, the book icon back to the text); Listening's player
> and its questions (the headphones back to the clip, the sentence and the word alone);
> Speaking's warm-up and conversation (the words to use, the microphone, typing
> instead, the lesson at the end); Spelling's clue, hint, tiles and Check; Writing's
> task, box and Check. The tutor waits for the tour before speaking. Each phase's
> trigger is keyed — the passage and the questions share a place in the tree, and the
> questions had inherited the passage's spent trigger. **564** tests green.

> **2026-10-08 — My Words showed only the first 50 words (ADR-127).** **Deployed
> 2026-10-08**: `06969f7` Live on Render (no migration, no data touched). APK 1.3.1
> (arm64-v8a, versionCode 2005) handed to students as `~/Desktop/WordOS.apk`. `GET /words` takes `offset`, and the order has an `Id` tiebreak.
> The screen loads 20, then 10 per scroll step, until every word is listed.
> Tests: `mobile/test/word_list_paging_test.dart` and
> `OnboardingAndHubTests.The_word_list_can_be_read_from_any_row_without_gaps_or_repeats`.
> Verified 2026-10-08 on the iPhone 17 simulator against the local API with a 155-word
> account: opens with 20, deletes at depth 60 without jumping to the top, reaches all
> 153 remaining words once each (`integration_test/my_words_paging_test.dart`, run with
> `--dart-define=WORDOS_TEST_EMAIL=… --dart-define=WORDOS_TEST_PASSWORD=…`). The test
> words were deleted afterwards. The local demo account is back to 35.
> To ship it: deploy the API **first**, then release the app. An old API ignores
> `offset`, so a new app talking to it stops at 20 words. A step that adds nothing
> ends the list, so it does not loop.

---

## Phase status

| Phase | Name | Status |
|-------|------|--------|
| 0 | Foundations & planning | ✅ Done |
| 1 | Flutter foundation (design system, contract layer, mock backend) | ✅ Done |
| 2 | Identity & onboarding | ✅ Done |
| 3 | Core surfaces (Hub, Add Word, Vocabulary, Settings) | ✅ Done |
| 4 | Five skills + Weekly Review | ✅ Done (against the mock) |
| 4.5 | Demo review round 1 (product owner feedback) | ✅ Done |
| 5 | C# backend (ASP.NET Core + PostgreSQL) | ✅ Contract complete on real PostgreSQL |
| 6 | Python AI service | ✅ FastAPI + real Gemini, token-authenticated |
| 7 | Integration (swap mock → real, voice capture) | ✅ All five skills on the real API; voice conversation built |
| 8 | Analytics & Owner dashboard | ✅ Real PostgreSQL-backed analytics |
| 8.5 | Admin & Product Intelligence website (ADR-125, ADR-132) | ✅ Built, local only — decisions, changes, notifications, dictionary added 2026-11-03 |
| 9 | Hardening & pilot | ⬜ Not started |

## Admin & Product Intelligence website — 2026-10-04 (ADR-125)

The product owner's brief: an Arabic, RTL admin site that goes from "is the product
working?" to one learner's single answer. Built end to end and running against the real
local backend; **not deployed yet**.

| Part | Where | State |
|---|---|---|
| Website — 9 sections + drill-downs | `admin-web/` (React · Vite · TS) | ✅ Overview, Users (+attention, cohort compare), User 360 + Timeline, Learning & skill drill-down, Behaviour/UX + friction drill-down, Retention, Problems, Feedback, Ask-the-data, Settings |
| Admin API | `backend/src/WordOs.Api/Admin/` → `/api/admin/intel/*` | ✅ in-memory analytics over existing tables + the new log |
| Event log | `analytics_events` (migration `AdminIntelligence`) | ✅ attempts + time, AI failure reasons, abandoned sessions, AI latency, phone events |
| Phone telemetry | `mobile/lib/core/analytics/` | ✅ translation, audio, hints, feedback reading, exits, App Time, notifications, API errors |
| Investigator | `IntelInquiry` + `ai-service` `/ai/admin/investigate` | ✅ real Gemini verified; rules fallback when it is down |
| Roles & audit | `Analyst` role, `admin_audit_events` | ✅ contact details masked for Analyst |
| Feedback topics + internal notes | learner dialog + admin page | ✅ |
| Hosting | Dockerfile builds the site into `wwwroot/admin`; API serves `/admin` with a strict CSP | ✅ verified locally |

**Verified:** backend **197 domain + 499 API** (10 new in `AdminIntelTests`) green on real
PostgreSQL · Flutter `analyze` clean, **555** tests green · AI service suite green (3 new) ·
every `/api/admin/intel` route answered 200 on `wordos_dev` in ~40 ms · the site driven in the
browser against real data: login, Overview, skill drill-down, Retention, User 360 + Timeline,
and an investigation through real Gemini ("لماذا ينسحب المستخدمون من Speaking؟", 3.4 s, the
model correctly flagged the one-session sample).

**Running it locally:**

```bash
./wordos start                      # API + AI service
cd admin-web && npm install && npm run dev      # http://localhost:5180/admin/
cd admin-web && npm run dev:mock    # no backend: invented data, bannered
```

Sign in with an Owner account (locally `owner@wordos.app`; production `ahmed@gmail.com`).

**Deployed 2026-10-06.** `AdminIntelligence` applied to Neon as `wordos_migrator` (50 users,
1,104 words before and after; a learner-data backup without the lexicon was taken first, kept
outside the repository), the four new tables granted to `wordos_app` and checked with
`has_table_privilege`, then `db50f97` pushed and served at `https://wordos-api.onrender.com/admin/`.
**Still to do:** install a build of the app carrying the tracker, or every phone-side chart stays
empty — and says so.

## Demo review round 2 — 2026-09-10

Three items from the product owner, all shipped and all against the real backend.

| Item | Status |
|---|---|
| Delete a word from My Words | ✅ Soft delete (ADR-071) — swipe a row or the word's own screen |
| The dictionary's meanings are wrong; let the learner write one | ✅ `customMeaning` (ADR-072) — the word is still the lexicon's, the meaning is theirs |
| A word added from a passage lands under a different meaning | ✅ `fromSessionId` (ADR-073) — the server answers from its own stored glossary |

**What was actually wrong with the third one.** The reading sheet showed the
passage's gloss and then discarded it on "add": it fetched the dictionary senses
and picked whichever *read* closest, falling back to `senses.first`. For a word
with six senses that is a coin flip, and it was also the client deciding a
question that belongs to the server (rule R1). The guessing is gone.

**The lexicon complaint is measurable.** From the live database, `sell` offers
`أَقْنَعَ بِـ · باع · بِيعَ · بَاعَ · قُبِلَ · إقناع بالشراء` — "persuade to" first,
three vocalisations of one verb, and the wanted meaning second. Re-ranking would
not fix the glosses; letting the learner write one does.

**Found and fixed while doing it — the Flutter suite was not running at all.**
Every widget test that signed in was pointing at a real HTTP server, because
`WORDOS_MOCK` defaults to `false` (right, for a device build) and `LoginScreen`
read `AppEnvironment.current` **statically**, behind the provider, so no test
override could reach it. 75 of 369 tests failed, and the failure read as
"Found 0 widgets with text 'Skills Hub'" — a UI regression that had not
happened. The environment now comes from the provider, and `testOverrides` pins
the mock so a widget test cannot depend on a server being up.

**Verified against real Gemini**, not only against the tests. A generated
passage was searched for a word whose gloss disagrees with the lexicon's first
sense — the exact shape of the bug — and adding it now stores the passage's
meaning: `Learning` → **تعلم**, where the old client stored the dictionary's
**اكتسب (صيغة الاستمرار)**.

| A learner-written meaning is checked by the AI | ✅ `POST /ai/meaning/check` (ADR-074) — rejects with suggestions; the learner may still insist |

**The checker, in one line:** it runs only on the path where the learner
invented the meaning, it reports rather than decides, and if it cannot be
reached nothing is saved. `book = إنسان` comes back as *"إنسان تعني human،
بينما book تعني كتاباً أو عملية الحجز"* with `كتاب · حجز · سجل` to tap, and
**احفظها كما كتبتها** underneath for the learner who knows better.

**Two bugs it found, both in the wiring, both only visible by running it.**
The checker was sent the *commonest* sense, so `book` arrived as "a set of
printed pages" and `يحجز` was rejected — the exact meaning ADR-072 exists to
allow. Sending "every sense" then turned out to be nine nouns, because `book`'s
three verb senses rank below them and `Take(8)` cut them all. Senses are now
spread across parts of speech.

**Verified in the app itself**, on the iOS simulator against the real backend
and real Gemini — not only in tests:

* deleting `several` by swipe → the confirmation names the word → the list goes
  6 → 5, and SQL shows the row still there as `Deleted` with `CurrentSkill =
  Writing` preserved;
* Add Word for `sell` shows the lexicon's bad order — `أَقْنَعَ بِـ` first — with
  "اكتب المعنى بنفسك" after the third meaning, and a non-Arabic meaning is
  refused with the localized `اكتب المعنى بالعربية.`;
* writing `إنسان` for `book`: the sheet stays open with the text still in it,
  the checker's sentence beside it and three tappable suggestions; tapping
  `حجز` saves it as `Approved`, and SQL shows the three sources side by side —
  `Learner/Approved`, `Passage/—`, `Lexicon/—`;
* a generated Reading passage, tapping `hidden`: the sheet says **مخفي**
  (adjective), and adding it stores **مخفي** / `adjective` / `Passage` — where
  the dictionary's first sense is `أَخْفَى (التصريف الثالث)`, a verb.

**Found while running it:** the "write your own" card never appeared for the
most ordinary search there is. `sell` returns `sell`, `selling`, `seller` and
`sell off`, so the rule "every candidate shares one text" was false and the
offer was silently absent. It now keys on the word the learner actually typed,
and sits after the third meaning rather than below twenty.

**Also:** `Debug.xcconfig` now carries two `DART_DEFINES` lines —
`[sdk=iphonesimulator*]` pinned to `127.0.0.1`, `[sdk=iphoneos*]` holding the
LAN address that `./wordos ip` rewrites. The Mac's address changed mid-session
and the simulator hung on a loading spinner with nothing to say why; a simulator
shares this Mac's network stack and never needed the LAN address at all.

**Verification:** `flutter analyze` clean · `flutter test` **386/386** ·
backend **94 domain + 373 API** green on real PostgreSQL · a curl walkthrough of
add-with-written-meaning → refuse English → refuse unknown word → delete →
delete again → re-add, with the rows confirmed by SQL.

## Demo review round 1 — status

Product-owner feedback of 2026-08-15, worked in order of dependency.

| # | Item | Status |
|---|------|--------|
| 1 | Welcome screen composition | ✅ Brand mark lifted; form block optically centred below it |
| 2 | **Arabic by default**, switchable in Settings | ✅ `AppPreferences`, persisted; device locale deliberately ignored (ADR-010) |
| 3 | Interests: encourage many + "Other" free text | ✅ Shared `InterestsEditor`; custom entries de-duplicated |
| 12 | Interests editable later from Settings | ✅ Same editor, add/remove, keeps ≥1 |
| 4–6 | Placement: real algorithm + documentation | ✅ Adaptive Rasch/EAP (ADR-009), [`06-PLACEMENT-ALGORITHM.md`](06-PLACEMENT-ALGORITHM.md) |
| 46 | Spelling must not carry a CEFR level | ✅ Nullable levels (ADR-008); measured via accuracy + input mode |
| 8–11 | Developer Dashboard: overview, users, drill-down | ✅ Owner-only area, charts, per-user journey |
| 13 | Developer tools out of learner Settings | ✅ Moved into the Owner area |
| 14–22 | Vocabulary: validation, meanings, duplicates | ✅ Client + rules done; real lexicon is a Phase 5 data task (ADR-012) |
| 23–48 | Rework the five skill sessions | ✅ Reading context, Listening audio-first, Speaking conversation, Writing "use the word", Spelling per docs |
| 29–31, 47–48 | In-session learning loop + repeated errors | ✅ Requeue, attempt cap, first-attempt-only pass |
| — | Level progression + archiving (closed a known gap) | ✅ `LevelEngine`, ADR-013, level history in the dashboard |
| 51–52 | Exception/resilience pass | ✅ Typed error taxonomy, session recovery, audio fallback |
| 55–59 | Test expansion | ✅ 99 tests incl. failure injection and security |

**Decisions taken 2026-08-15 (all confirmed by the product owner):**
ADR-011 — backend stays **ASP.NET Core + PostgreSQL**; Firebase rejected as the
system of record. ADR-012 — vocabulary comes from a **server-side lexicon**
joined on WordNet synset id from CEFR-J + Open English WordNet + Arabic WordNet;
**no AI-generated meanings**, and Arabic WordNet is approved as a lexical
resource. ADR-001 — skill order **confirmed** as
`Reading → Listening → Speaking → Writing → Spelling`; no longer open.

**Security:** [`07-SECURITY.md`](07-SECURITY.md) is the binding requirement set
for the backend, with an implemented/specified split. The client audit found no
secrets; two client gaps were found and fixed (cleartext transport allowed in
release, no 401 recovery).

## Backend status (Phases 5–6)

`backend/` and `ai-service/` are built and running against real infrastructure.

| Area | State |
|------|-------|
| Solution | `WordOs.Api → Infrastructure → Application → Domain`, .NET 10 |
| Database | PostgreSQL 17, schema created **only** through EF Core migrations; two roles (`wordos_migrator` owns DDL, `wordos_app` has no DDL rights — verified by attempting `CREATE TABLE` as the app role) |
| Lexicon | CEFR-J + Open English WordNet + Arabic WordNet joined on synset id; raw datasets gitignored, import is transactional |
| Auth | Argon2id, JWT + rotating refresh tokens with family revocation, `/admin/*` behind `OwnerOnly` |
| Placement | Rasch 1PL + EAP, adaptive selection by Fisher information, 12–22 items |
| Sessions | All five skills, in-session requeue loop, resume endpoint |
| Weekly review | Measurement only (R9) — no path from it to any pipeline write |
| AI | FastAPI → Gemini `gemini-3.1-flash-lite`, JSON-schema-constrained output, `X-Service-Token` required, prompt versions recorded per session |
| Exposure | Credited when generated content actually reuses an Active word, once per session, enforced by a unique index (ADR-018) |
| Tests | **467 green** (94 domain + 373 API over real PostgreSQL), plus 386 Flutter widget tests and 3 real-stack integration journeys |

Verified end to end with real Gemini, not mocks: register → interests → add two
dictionary words → Reading session (generated passage using the learner's
interests, five comprehension questions, per-word context questions) → answer →
complete → Listening → Speaking → Writing (Gemini flags "a research" as a
grammar slip; the backend still passes it, per ADR-015) → weekly review, with
each step's rows confirmed by SQL against `wordos_dev`.

**Rules held under test:** the answer key never appears in any client response;
a session belonging to another learner returns 404, not 403; a wrong answer
requeues and costs the pass; failing Writing leaves Reading/Listening/Speaking
`Passed`; an AI outage produces a complete session flagged `usedAiFallback`.

**Not yet done:** voice capture for Speaking, and analytics endpoints.

## What exists right now

A complete, runnable **Flutter app** in `mobile/` covering the whole learner journey against a
contract-accurate mock backend.

```
Login / Register → Interests → Placement test → per-skill levels
   → Skills Hub → Add Word → Reading · Listening · Speaking · Writing · Spelling
   → Session results → Weekly Review → Vocabulary (Learning/Active/Archive) → Settings
```

**Verification:** `flutter analyze` clean · `flutter test` **380/380 green**
(the count in this file said 118 for a long time; the suite had grown and, for
the last stretch, was not running at all — see demo review round 2).

Test suites:
- `test/word_pipeline_test.dart` — pins the learning rules (written as a spec for the C#
  backend, not as mock-implementation details).
- `test/placement_algorithm_test.dart` — the placement algorithm as a specification: all-correct,
  all-wrong, uneven skills, erratic answers, termination, no repeated items, option shuffling,
  protocol errors. Port these to xUnit in Phase 5.
- `test/developer_dashboard_test.dart` — **authorization first**: a normal learner is refused
  every admin endpoint with 403; registration can never produce an OWNER.
- `test/localization_test.dart` — Arabic default, persistence, RTL layout.
- `test/app_boot_test.dart` — boot → sign-in → Skills Hub.
- `test/learner_journey_test.dart` — driver-level walkthroughs: add a word, run a full Reading
  session, complete the Weekly Review, inspect Settings.

- `test/vocabulary_test.dart` — lookup and add-word rules: prefix autocomplete, multi-meaning,
  non-word, near-miss, duplicate `word + meaning`, same word different meaning, forged
  candidates and forged sense ids.
- `test/learning_loop_test.dart` — session shape (exactly five comprehension items, context
  sentences, listening-is-audio-only) and the loop itself: requeue, first-attempt-only pass,
  the retry cap, writing evaluation, speaking conversation.
- `test/resilience_test.dart` — failure injection: a dropped connection on session start and on
  answer submission, a dead speech engine, foreign session ids, abandoned sessions.
- `test/security_test.dart` — no key-shaped literal anywhere in `lib/`, cleartext transport
  refused in release, device storage limited to presentation state.
- `test/level_progression_test.dart` — the level policy and archiving rule (ADR-013): promotion
  by one step at ≥85%, demotion below 70%, the evidence window, C2/A1 ceilings, the
  weakest-skill proven level, and archiving that never fires on a manual level change.

Six real bugs the new suites caught during development, all fixed:

1. The offline free-text scorer gave a one-word answer ~33 % credit — a single word trivially has
   100 % lexical "variety", and variety was an additive term rather than a discount on length.
2. The placement confidence mapping demanded a posterior SE unreachable at realistic item counts,
   so *every* placement reported low confidence.
3. `MetricTile` overflowed its fixed-ratio grid cell whenever a caption wrapped.
4. `ColumnChart` computed its bar height by subtracting a guessed label height, overflowing by a
   couple of pixels; it now uses `Expanded` + a height factor.
5. **`ref` was used inside `SessionScreen.dispose()`** — Riverpod throws once teardown starts, so
   backing out of a session mid-way crashed. The API is now captured in `initState`.
6. `TtsService` scheduled a 5-second timeout timer during configuration and disposal, which
   outlived the widget tree on any platform without a speech engine.

### File map (`mobile/lib/`)

| Area | Files |
|------|-------|
| App shell | `app/wordos_app.dart`, `app/router.dart` (guards follow server `onboardingStage`) |
| Design system | `core/theme/app_tokens.dart`, `app_theme.dart`, `skill_visuals.dart`, `core/widgets/app_widgets.dart` |
| Localization | `core/l10n/app_strings.dart` (en + ar, RTL) |
| Models | `core/models/*.dart` — mirror `docs/05-API-CONTRACT.md` exactly |
| API | `core/api/wordos_api.dart` (contract), `http_wordos_api.dart` (real, ready), `api_providers.dart` (swap point) |
| Mock backend ⚠️ | `mock_backend/` — disposable rule simulation, deleted in Phase 7 |
| Auth | `features/auth/` — session controller, login, register |
| Onboarding | `features/onboarding/` — interests, placement (+ inline result) |
| Hub | `features/hub/` — bottom-nav shell, Skills Hub |
| Words | `features/words/` — add word, vocabulary tabs, word detail with event history |
| Sessions | `features/session/` — all five skills in one payload-driven screen + result view |
| Review | `features/review/weekly_review_screen.dart` |
| Settings | `features/settings/settings_screen.dart` — levels, targets, interests, theme, language |
| Developer ⚠️ | `features/developer/` — Owner-only overview, users, drill-down, mock time-travel |
| Placement ⚠️ | `mock_backend/engine/placement/` — adaptive engine, item bank, scorer (disposable) |
| Preferences | `core/storage/app_preferences.dart` — the *only* device-owned state (ADR-010) |
| Audio | `core/audio/tts_service.dart` — normal/slow TTS for Listening |

### Rules already encoded (and covered by tests in `mobile/test/word_pipeline_test.dart`)

- A new word opens **only** the first skill; the rest stay `PENDING`.
- Passing a skill schedules the next one `skill_interval_days` later; it is genuinely not
  startable before then, and stays waiting (not lost) if the user disappears for a week.
- Failing a skill keeps every already-passed skill and retries only the failed one.
- Five passes → `ACTIVE`, `currentSkill = null`.
- Session size is capped by the per-skill daily target; targets clamp to 5–15.
- A manual level change moves only the *user-selected* level.
- Weekly Review requeues wrong answers, scores first-pass accuracy, and leaves every skill
  status untouched.

## Known gaps / deliberate deferrals

1. **Mock state is in-memory** — restarting the app resets it (a seeded demo user with words
   spread across the lifecycle is recreated each launch). Real persistence arrives with Phase 5.
2. **Speaking is a hands-free voice conversation** (ADR-020): the tutor speaks, the microphone
   opens by itself, silence ends the turn. Verified with faked platform services; a physical
   device is still needed to confirm the real recogniser, since the simulator cannot listen.
3. **Exposure counting is only half wired.** The backend increments it when a word is met in a
   weekly review; the other source — the AI reusing an Active word in generated content — is
   still open (Phase 7). Archiving already reads it as a priority signal, never a limit (R8).
4. **Speech recognition** for Speaking, and pronunciation assessment with it, land in Phase 7.
5. **Archiving and level progression are implemented and tested** (ADR-013), but only against
   the mock. They are the rules the C# `Levels` module must reproduce.

## Phase 7 — where it stands

**All five skills are now verified through the real Flutter UI** against
Flutter → ASP.NET Core → AI service → Gemini → PostgreSQL, on a booted
simulator. Three integration journeys, all green:

| Journey | What it drives |
|---|---|
| `real_backend_journey_test.dart` | register → interests → 22 adaptive placement questions → Hub → autocomplete → add a sense → Reading → weekly review → relaunch |
| `five_skills_test.dart` | one word carried Reading → Listening → Speaking → Writing → Spelling → **Active**, each screen on a word that genuinely arrived there |
| `session_resume_test.dart` | leave and relaunch mid-session on **every** skill |

Confirmed by SQL afterwards: `research` reached `Active` with all five
`word_skill_states` at `Passed`, Reading and Listening carrying real
`gemini-3.1-flash-lite` token counts and `UsedAiFallback = false`.

What each skill proved, on its own terms:

- **Listening** — the script is never printed, only spoken; a resumed session
  does not leak it either.
- **Speaking** — a real conversation with state across turns; there is no finish
  button because the **server** ends it once every target word has been used;
  a resumed conversation comes back with its transcript.
- **Writing** — Gemini flagged "a research" as an uncountable-noun slip and the
  backend passed the sentence anyway (§32 / ADR-015), with real feedback shown.
- **Spelling** — `LETTER_TILES` with a hint that reveals the opening letters and
  length; unlevelled in Settings, asserted against what the UI renders
  (ADR-008).

The two-day gaps are collapsed for these runs via `WordOs__SkillIntervalDays=0`
— a harness setting, not a committed default. The gap itself stays pinned by
backend tests that assert both the schedule and the 409 for starting early.

**Bugs this found, all in the app rather than the tests:**

1. **The Listening screen crashed on layout.** The theme gives every
   `FilledButton`/`OutlinedButton` `Size.fromHeight(54)` — an *infinite* minimum
   width — so an unflexed one inside a `Row` fails layout outright. The
   slow-speed button was unflexed; so was the Spelling "Check" button after a
   `Spacer`. Both fixed, and the codebase re-scanned for the pattern.
2. **A resumed conversation lost its history** — the server sent only the
   opening line, so a returning learner saw an empty chat. It now returns the
   whole transcript.
3. **A wrong first answer sent the learner back to the passage.** Resume keyed
   off `answered`, which counts *cleared* items — and a wrong answer requeues
   without clearing. The server now reports `attempted`, which is the honest
   signal.
4. The login screen prefilled the mock demo account against the real API,
   handing learners credentials that cannot work. Now mock-only.
5. `WordOsConfiguration` was constructed with its defaults and bound to nothing,
   so none of the "tunables" were tunable — squarely against rule R3. It is
   configuration now, with the documented production values as defaults.

**Known gap, not fixed:** Speaking and Writing sessions record no `AiModel` or
`PromptVersion`, because only content generation calls `SetContent`. Reading and
Listening are attributable; the other two are not, which weakens the
prompt-change attribution `MVP Core.txt` §62 asks for.


The Flutter app runs against the real backend. Verified by
`mobile/integration_test/real_backend_journey_test.dart`, which drives the
**real UI** on a simulator against the running stack — no mock anywhere in the
chain:

```
register → interests → 22 adaptive placement questions → Skills Hub
  → autocomplete "research" → pick a sense → add
  → Reading session (Gemini passage, 5 comprehension + context questions)
  → answer → result → weekly review
  → relaunch → session resumes where it was
```

Placement assigned real per-skill levels from those answers
(Reading A2+, Speaking B2, Spelling null — ADR-008 holding end to end), and every
row is in PostgreSQL.

**Client changes, all connection rather than redesign** — no screen was
rebuilt:

| Area | What changed |
|---|---|
| Auth | Refresh tokens stored beside the access token; a 401 refreshes once and replays the original request, so an expired token never interrupts a session. Concurrent 401s share one refresh. |
| Restore | Being offline at launch no longer signs the learner out — only a rejected session does. |
| Words | `POST /words` sends the **sense id**, not a meaning the client picked. |
| Sessions | Start returns the open session if there is one; the screen resumes from server progress instead of assuming item one; backing out no longer abandons. |
| Errors | 401/403/404/409/429/5xx each map to a typed `ApiException`; ASP.NET validation problems are flattened to per-field messages. |

**Server changes found by connecting the client** — each one a real gap:

1. `/me` and the auth responses omitted `skillLevels`, so Settings would have
   silently shown A1 for every learner.
2. `GET /words/{id}` did not exist, and word responses carried no `skills`, so
   the pipeline view had nothing to draw.
3. `POST /sessions/{skill}/start` replaced an unfinished session instead of
   resuming it — losing answers and spending a second Gemini call.
4. **The rate limiter ran before authentication**, so every "per-user" budget
   was really per-IP: one learner could exhaust the AI allowance for everyone
   behind the same NAT. Fixed, and pinned by a test.
5. Rate-limit budgets were hard-coded, against rule R3. They are configuration
   now, with the production values as defaults.

**Since done:** the hands-free voice conversation (ADR-020), end-of-conversation
Speaking evaluation (ADR-019), AI attribution on Speaking and Writing, and real
PostgreSQL-backed Owner analytics. `mobile/lib/mock_backend/` survives only
because the widget suite runs on it.

## Next up

The backend now implements every contract the client consumes, so the mock has
served its purpose.

1. **Try the voice conversation on a physical device.** The loop is built and
   unit-tested with faked platform services, and the app falls back to typing
   where listening is impossible — which is what the iOS Simulator does, so the
   simulator cannot prove the microphone half. A device run is the only way to
   confirm the real recogniser ends turns where a learner expects.
2. **Delete `mobile/lib/mock_backend/`** and the mock-only "skip 2 days" control.
   It is kept **only** for the widget suite, which runs entirely on it; it is
   never evidence that the real API works — the four integration journeys are.
3. Pronunciation assessment remains deliberately out of scope (ADR-020).
4. **Deploy the admin website** — migration, grants, image, then a tracker-carrying app
   build (see the section above).

### Running the stack locally

```bash
```bash
./wordos start     # both services, with a health check and the address to use
./wordos stop      # both of them; PostgreSQL is left alone
./wordos status    # what is up, and whether the app is pointed at this Mac
./wordos ip        # after the Mac's address changes, repoint the Xcode build
```

Or by hand:

```bash
# AI service (holds the Gemini key; never reachable from Flutter)
cd ai-service && uvicorn app.main:app --host 127.0.0.1 --port 8099

# API — Development is required, user-secrets only load there
cd backend && ASPNETCORE_ENVIRONMENT=Development \
  dotnet run --project src/WordOs.Api --urls http://127.0.0.1:5199
```

`dotnet` lives at `/usr/local/share/dotnet` and is not on the default PATH;
`dotnet ef` needs `~/.dotnet/tools` too. Secrets (`Jwt:SigningKey`,
both connection strings, `AiService:Token`) are in user-secrets, not in any file
under version control. Production must use real secret management and a
migration role **without** `CREATEDB`.

## Session log

| Date | Work |
|------|------|
| 2026-10-05 | **A minimum passage, and ten words a session below B1** (ADR-126, local only, not pushed). Three words at A1 gave five lines, too few to question. Passages now start from a band minimum (50 words A1–A2+, rising to 130 at C2) and grow to the band's full length at the session cap. The backend caps a session at 10 words up to A2+ (`LowerBandMaxSessionWords`, `LowerBandCeiling`); from B1 the daily target runs to 15. Measured: A1 1 word 14 s (six sentences), 10 words 19 s; B1 15 words 43 s; C1 15 words 64 s. `reading-v11`, `relevel-v8`. |
| 2026-10-04 | **Length follows the number of words** (ADR-124, local only, not pushed). The band's seconds (A1 24 … C2 74) are what ten words get; fewer words get proportionally less (floor: four sentences), and fifteen get ten seconds more. Measured A1: 3 words 9.6 s, 5 words 9.9 s, 10 words 19–21 s, 15 words 32 s; B1 21/47 s; C1 30/62 s; every word present. `reading-v10`, `relevel-v7`. |
| 2026-10-04 | **Original passage prompts restored; only the length changed** (ADR-123, local only, not pushed). The product owner rejected a "connected story" rule: the original prompts' articles were what they wanted. The prompts are the committed wording plus one line: the clock is the preferred length and may run up to 10 s over (reading: a fifth). Many target words stretch a clip within that room, so none is dropped. Measured: 5 words A1 18.5 s … C2 83 s; 15 words A1 26–28 s with every word present. `reading-v9`, `relevel-v6`. |
| 2026-10-03 | **Listening by the clock, and a re-told listening passage stays one** (ADR-122, local only, not pushed). Moving a Listening session from B2+ to C1 gave a 4:57 clip: `/ai/content/relevel` was hard-coded to reading length. It now carries `listening`. Lengths per the product owner: a level and its "+" share one length, +10 s a pair — A1 24, A2 34, B1 44, B2 54, C1 64, C2 74 s — converted at the voice's measured pace per band. Measured on real audio: A1 22–24 s, A2 34–35, B1 40–48, B2 47–48, C1 60–63, C2 72–77, C1 re-told 61–74. Reading paired the same way. `reading-v8`, `relevel-v5`. Tests: AI service green, domain 197, API 489. |
| 2026-10-03 | **Shorter Listening/Reading at low levels, and the Friday reminder removed** (ADR-121, local only, not pushed). An A1 clip ran 58 s because the floor of two sentences per target word × the default ten words outweighed the band. Listening now has its own per-band column sized in seconds (A1 ≈ 20 s … C2 ≈ 130 s), the floor is one sentence per word, and the prompt caps length both ways (`reading-v7`). Measured on Gemini: A1 listening 19–24 s, A2 40 s, B1 52–57 s. The reminder "five minutes now beats an hour on Friday" is never chosen by the server any more; `WORDS_DUE_SHORT_SESSION` replaces it, and old builds fall back on the kind, so a server deploy alone stops it. Tests: AI service green, domain 197, Flutter 555. |
| 2026-09-29 | **Speaking: text with its voice; a messenger-style chat** (ADR-116). Local only. The tutor's reply and greeting are shown only once their voice is ready (`SpeechService.ready`), bounded by the voice's own time limit. Sent lines appear at once and the box clears, the list follows the newest line, dots show while the tutor prepares, a failed send returns the line to the box, English is laid out left to right, and the box grows to four lines. Edge connections are capped at 4 for the whole process (a reply's second piece went from 14 s to about 1 s). Flutter 547 (+6); AI service 192 (+2). |
| 2026-09-30 | **Length follows the level** (ADR-117). Local only. The tutor's turn is now sized by band: A1 2 sentences/16 words up to C2 4/55, not counting the "Try to use" line (`speaking-v10`). A turn past 1.5× its band gets one rewrite with the "Try to use" line kept as it was. A specialist word keeps its sense when simplified. The passage floor is now two of the band's own sentences per word (A1 with five words: 168 → 95 words; B1 listening is no longer the length of A2). A stalled Edge sentence is fetched again after 2 s + 0.02 s/char (a 10.9 s stall seen while measuring). Measured live per band. AI service 212 (+20); backend 195 + 485 and Flutter 547, unchanged and passing. |
| 2026-09-30 | **Reading's words can be heard; a finished weekly review can be practised** (ADR-118–120). Local only. A profile build may call the API on a private network over http (ADR-118), for a release-speed tester APK; release still refuses cleartext. Reading's word questions have the normal and slow speaker pair beside the question (ADR-119). After this week's challenge the hub card offers its words again as practice (`POST /api/weekly-review/practice/start`, migration `WeeklyReviewPractice`), and a practice records nothing: no review mark, no exposure, no `ReviewCompleted` (ADR-120). Also fixed: context sentences in Reading rendered right-to-left in Arabic (full stop at the start), and the highlight marked "deliver" inside "delivery" instead of the word itself. Verified on the Android emulator and end to end against the local API. Backend 195 + 488 (+3); Flutter 555 (+8). |
| 2026-09-29 | **Product review round** (ADR-112–115). Local only; one migration (`SpellingHintStart`). (1) A rejected meaning is never saved: no "accept anyway", and suggestions are offered as one-tap choices. (2) Speaking ends only when every word is used; requests ("another question with X", "what does X mean", "how can I use X in a sentence") are not usage, checked by `LearnerRequests` in C# plus the model's `learner_intent`; prompt v7 pitches questions at the learner's level and keeps specialist words to everyday situations; the fallback tutor's used/named mix-up is fixed. (3) Settings keeps skills in pipeline order. (4) Spelling's hint start is a setting, automatic by level by default. Tests: domain 195 (+44), API +16, Flutter 541 (+4), AI service 190 (+6). |
| 2026-09-29 | **Every word in the server voice; a session's audio fetched ahead** (ADR-111). Local only. Every utterance with an id now uses the server voice. Words are fetched as their own clip, never cut from a passage, and the slow button replays the same clip. A word waits at most 6 s before the phone says it. When a session opens, its audio is fetched in the order it will be heard (passage, then each question's sentence and word, then warm-up words). A press jumps the queue. The voice has its own rate limit (120/min), so prefetch cannot starve the tutor or the microphone. Verified in the simulator: opening Listening fetched the questions with no taps, and play started at once with no new request. Tests: Flutter 537 (+9), API 468 (+1), domain 151. |
| 2026-09-29 | **Edge's Ava voice for the tutor and Listening, Gemini behind it** (ADR-110) — local only. Chosen by ear in `labs/tts_lab` (new: Edge, Azure, Google, Gemini, Orpheus side by side). `TTS_PROVIDERS=edge,gemini`. Edge's own word marks, no Groq. Sentences fetched four at once and joined, because Edge speaks at real-time pace (1,400 chars: 57 s → 11–16 s). AI service +22 tests since ADR-109 (184 pass); Flutter 528 pass, unchanged. **To deploy:** `edge-tts` is in `requirements.txt`. No key is needed for Edge. |
| 2026-09-29 | **The tutor's "tsh" at the end of each piece** (ADR-109). `gemini-3.8-flash-lite-tts` ends every clip with ~125 ms of full-scale static; `clean_edges` now silences an isolated click or loud burst at either edge before timing and encoding. Verified on the recorded clip: burst gone, speech identical sample for sample; none of the 64 STT bench clips changed. AI service +6 (168 pass). **Found: the free voice quota is 10 requests a day per model**. Learners need a billed voice key before ADR-108 is deployed. |
| 2026-09-29 | **The tutor and Listening speak in Gemini's voice (Kore)** (ADR-108) — **local only, not deployed.** `POST /api/speech/synthesize` → AI service `/ai/synthesize`: Gemini TTS (three models in turn) → Groq word timestamps → aligned to the text (also the check that the audio says it) → MP3. In the app a `HybridSpeechProvider` behind the existing seam: passages fetched ahead in a few pieces, each sentence played as its slice, word positions reported as before, the phone's voice on any failure. Single words and placement keep the phone's voice. Fixed on the way: Listening's clock counted fetch time; `./wordos` ran the AI service on another checkout's Python. Tests: AI service +19 (162 pass), API +9 (618 pass), Flutter +21 (528 pass). **To deploy:** the image needs `lameenc` (in `requirements.txt`) and the free Gemini key on the AI service. |
| 2026-09-29 | **Speaking is transcribed by the server** (ADR-107) — **local only, not deployed.** The phone records; `POST /api/speech/transcribe` → AI service `/ai/transcribe` → Gemini (separate free key `STT_GEMINI_API_KEY`, one retry) → Groq `whisper-large-v3` on failure. Chosen from a measured bench (`labs/stt_lab/bench/`, 64 clips × 4 engines). Draft-then-review flow unchanged; a failure now says so. Verified end to end in the iOS Simulator with the demo account. Tests: AI service 21 new (all 143 pass), API 13 new (all 609 pass), Flutter 13 new (all 507 pass). **To deploy:** set `STT_GEMINI_API_KEY` and `GROQ_API_KEY` on the Render AI service, then ship API + app together — an old app keeps using the phone recogniser and is unaffected. `labs/stt_lab/` is a throwaway test app, not part of the product. |
| 2026-09-28 | **Students saw the app load for ever** (ADR-106). The rate limiter keyed anonymous traffic by the socket address, which on Render is Render's proxy for everyone: sign-in, registration, password reset and **refresh** shared one budget of 10 per 15 minutes across all learners, and refresh is spent every time the app opens after the 15-minute access token lapses. Proven on production — a request from an unrelated machine was refused while this Mac held the budget. Now keyed by `True-Client-IP` (configurable, validated as an address). +2 API tests, the first confirmed failing on the old code. **Verified on production from the Render log:** the socket is `127.0.0.1` for every request (the bug), the key is now the caller's real address from `True-Client-IP`, and a forged `True-Client-IP` is still refused. (An intermediate "not fixed" was a bad probe — WebFetch runs on the same Mac; see ADR-106's addenda.) Added `RateLimits:ClientAddressEntry` and a log line on every 429 listing the address headers as received. |
| 2026-09-28 | **`habit = عادة` was taught as a robe** (ADR-105). A student's report, confirmed from production data: a learner-written meaning was stored beside the English definition of the lexicon's *commonest* sense — for `habit`, "attire worn by a member of a religious order" — and every generator reads the definition. 32 of 36 learner-written words carried it; at least twelve were a different sense (`sausage = نقانق` beside "a small airship"). Editing a meaning had the same fault. The meaning checker (`meaning-check-v3`) now reports which listed sense the learner means, by number, plus a definition of their meaning; the backend takes an exact Arabic match first, then the checker's validated sense, then the only sense, then the checker's definition — never the commonest sense's for a different meaning. Verified against Gemini on the old edition. 442 API (+6, all failing on the old code), 122 AI service (+9). No migration and no client change: the APK built today is unaffected. Production repair of the twelve words prepared and dry-run; applied only with the owner's go-ahead. |
| 2026-09-28 | **A full check before migrating production, and the fix it asked for** (ADR-102). The rebuilt dictionary shown on the simulator: `sell → يَبِيعُ`, `go → يَذْهَبُ`, `sold → بَاعَ` — and every English definition drawn with its punctuation at the front (`.money`, `:To move`), because three cards used a plain `Text` that inherited the Arabic interface's direction. Now `EnglishText`, which already existed for exactly this, with the alignment kept on the card's side (`EnglishText.interfaceStart`) so the definition stays under its meaning. Pinned by a widget test confirmed failing against the old code, and confirmed on the simulator after a clean rebuild — a signalled hot restart had not loaded it, and the screen kept showing the bug under green tests. **Everything run:** 487 Flutter, 151 domain, 436 API, 113 AI service, all green — including `DailyReminderTests`, fixed since 09-15. A 42-request endpoint sweep against the running service, every route: 42/42, after correcting 12 wrong assumptions in the sweep itself and two local test passwords that had drifted (reset through the forgot-password flow, which exercised it end to end). **Findings:** the contract listed a placement field, `skillIndex`, that the server has never sent (harmless — every client reads `?? 0`; now documented). The old app on learners' phones checked against the new contract: compatible. And the production dictionary switch had no written procedure and three orders that each break search — now `docs/09-DEPLOYMENT.md` §4½: migrate, pin `oewn-awn`, deploy, load, switch; rollback is one setting; after 1 October, because the load autoscales compute. Size measured: production ~120 → ~290 MB of 512. Then, for the release (ADR-103, ADR-104): the owner chose to **ship now on the old dictionary** and load the new one after the Neon allowance resets — so the code's default edition is `oewn-awn` again and only `appsettings.Development.json` asks for `wiktionary`, because a `wiktionary` default would have shipped an empty search to every learner. **Android Speaking lost everything said before a pause**: Android closes a recognition session on silence without a final result (or with an empty one), so the words were only ever a partial and the reopened session's first result replaced them. Now the unfinished segment is committed when a new session opens, an empty result never overwrites words, and results are scoped to their session so nothing is said twice — seven tests replaying Android's sequences, four confirmed failing against the old code (`"my name is Ahmed"` → `"Ahmed"`). Version `1.1.0+2`. 494 Flutter, 151 domain, 436 API. Release pending: two additive migrations on production, then push (docs/09-DEPLOYMENT.md). |
| 2026-09-18 | **The keyboard out of Spelling, and the meaning into the learner's hands** (ADR-100, ADR-101). "من قال لأهلك إنك تخليها بالكيبورد نكتب؟" — and right twice: B2 and above had been typing the word into a text field since the original spec, which nobody had decided, and which does not work, because a phone keyboard autocorrects, predicts and completes it. The exercise was measuring the keyboard. Every level now assembles the word from letter tiles and the text field is gone from the client, so no path raises a keyboard at all; difficulty was never the input method's job — it is the hint ladder, which already starts at the rung that suits the level and cannot be autocompleted. `FreeTyping` stays in the enum as a retired value because it is a stored string in two tables. **And a word's meaning is now editable, at any point in its journey**, which a learner could do on the way in (ADR-072) and never afterwards — the only way out of a gloss they had since understood better was delete and re-add, throwing away every day of the pipeline. `PATCH /words/{id}/meaning` changes the meaning and **nothing else**: not the state, the current skill, any skill's status, attempts or schedule, the exposure count or `addedAt`, pinned by a test that snapshots the whole journey across a change. The limit the owner set — "ضروري تكون بنفس المرادف" — is enforced by the dictionary, because the dictionary is the only thing that can *name* the word a meaning belongs to: `يحجز` on `create` is not "wrong", it is "that is `book` — shall I swap them?", and accepting deletes one and starts the other from Reading in the same transaction. There is deliberately **no override** for that refusal; a wording the dictionary has never seen goes to the checker instead, whose softer objection the learner may overrule as before (ADR-074). One crash avoided on the way: the dialog's text controller was created and disposed per edit, which disposes it while the dialog is still animating away — the same fault ADR-036 fixed in the dashboard, and the widget test caught it. 486 Flutter, 151 domain, 436 API. |
| 2026-09-18 | **Placement cut to eight questions, and the weekly challenge stopped forgetting what you forgot** (ADR-098, ADR-099). The product owner's words were "تحديد المستوى كثير أسئلة" and "نوصل في النهاية بنخليه بس تقريبي": twenty-odd questions to produce a number the level engine starts overwriting from the first real session. The test is now **three Reading, three Listening, one Speaking, one Writing** — no early stop, because at three items a stopping rule can only cost a question, and a length that varies between learners is harder to describe honestly beforehand. **Spelling left it**: its four items never produced a level, only the choice between letter tiles and free typing, which the first real spelling session settles anyway — everyone starts on tiles now, the six items stay in the bank and the diagnostic stays in the payload reading 0 of 0, so restoring the ladder is a config line. The nine grammar items went with it; they were extra *Writing* questions. **Three things had to change for eight questions to be honest.** A wrong answer may hold the level or lower it, never raise it — "closest remaining difficulty" pulls *upwards* from the floor, so a missed A1 item was followed by an A2 one, which over six questions corrected itself and over three is most of the test. That cap then left a struggling learner with nothing to be asked, so their test quietly ended at six: `rd_a1_3` and `ls_a1_3` are new, and the count holds for the learner who needs it most. And **one answer cannot place a skill** — measured, the old rule put every learner alive between A2+ and B2 on Writing whatever they wrote, including one who answered the entire test wrongly, because a single response cannot outweigh the population prior. Speaking and Writing are now asked last, their one item is pitched at what the rest of the test showed, and their band is estimated against a prior re-centred on it — borrowing the *location* and not the *certainty*, so the produced answer still moves the band and the reported confidence, computed from that one answer alone, stays near zero and the row reads "مبدئي". That is the one place skills are not measured separately and it is named in the ADR rather than left to be found. All wrong now places A1 across the board; all right places B2+/C1+. **The weekly challenge**: being *asked* used to retire a word, right or wrong, so the one word a learner had just proved they did not remember was the one word it never mentioned again. Recalling it — first attempt, the same standard the weekly score is computed to — is what retires it now; a missed word ripens again a week after the challenge that missed it. The migration backfills from `FirstAttemptCorrect`, or the change would resurrect every word every learner has ever answered. **Found on the way out**: the two new review tests turned `SecurityTests.Reusing_a_refresh_token_revokes_the_whole_family` red by adding rows to `refresh_tokens` and changing the query plan. The test was right and the code was wrong — under a frozen clock a rotation family shares one `CreatedAt`, so "the token this one was exchanged for" was whichever row the database happened to return first, and picking the unused grandchild over the used child answers a genuine replay with a fresh token (ADR-093). Now ordered by id as well as by time. 480 Flutter, 151 domain, 427 API. |
| 2026-09-17 | The dictionary rebuilt (ADR-096, ADR-097). The product owner's case was `sell = باع` — "مين باع sell؟" — and querying the table found three faults, not one: the sense rank was invented here so `go` led with `تُوُفِّيَ` (*pass from physical life*), `eat` with the corrosion sense and `house` with `لعبة بيت بيوت`; Arabic WordNet cites verbs in the past, which against an English infinitive reads as a tense that is not there; and CEFR was applied per (word, POS) to every sense, so all thirty senses of `go` were A1. Researched the alternatives: **no free API supplies all four** of word, learner definition, Arabic gloss and CEFR, and Cambridge — the only source with CEFR *per sense* plus an official English–Arabic dictionary — is commercial with no free research access, so the owner is approaching them while this ships. Built a second edition from Wiktionary via wiktextract (3.5 GB, downloaded resumably because a cable swap left `curl` sitting on a dead socket and that looks exactly like a slow server), with the Arabic form following the **English** inflection — the owner's own sharper formulation: `sell → يبيع`, `sold → باع`, `selling → بَيْع` — read from the Arabic entry's own paradigm rather than conjugated. Measuring it found what sixty sample words could not: Wiktionary is concentrated in common vocabulary (17.7 % of the 10k–50k band against 48.8 %), so the import fills its own gaps from the first edition, ranked below every genuine row — now better in **every** band, 92.2 % of the commonest thousand against 85.4 %. Both editions live in one table and `LexiconEdition` chooses, so going back is a setting. Six faults caught before or just after import: the wrong translation field (1,951 senses instead of 20,613), `taked`/`runed`/`wining`, archaic `readen`/`putten`, `go → غُو` the board game, `go → goodbye` from a −1 rank, and `"have sex"` sitting in the Arabic export as a headword. Also fixed the clock-dependent reminder test that passed or failed by the hour. 145 domain, 425 API. |
| 2026-09-17 | One question, one button (ADR-095). A Writing question carried its own "check" under the text field while the foot of the screen held a "next" that stayed disabled until the answer came back — two buttons for one decision, with the dead one under the thumb. The footer now does both in turn for every skill that ends in a check: "check" until the verdict is on screen, then "next" (or "finish"). It is disabled while there is nothing to check — an unchosen option or an empty box — and rebuilt from the text field's own notifier rather than a `setState` per keystroke, because `_next()` clears that controller inside a `setState`. Spelling keeps its own button, beside the letter tiles it commits. Three of the five new assertions confirmed failing against the two-button version. 479 Flutter tests. |
| 2026-09-17 | **Five reports, and two of them were the same bug wearing different clothes** (ADR-092, ADR-093, ADR-094). **The word journey still ran the old pipeline**: the hub builds its cards from `SkillsOrder` and obeyed ADR-087 immediately, but a word's skills were sent `OrderBy(s => s.Skill)` — the enum's *declaration* — so My Words, the word detail and the Owner's dashboard all drew Writing before Spelling while the app ran the other way. Nothing failed; an ordering bug looks like a working screen. Now ordered by `PipelinePosition`, and the tests compare against `SkillsOrder` itself so they cannot drift with it. **Learners were being signed out by their own network** — two causes. The refresh exchange read *every* failure as a refused session, so a timeout, a dead socket or a server still waking up deleted the credentials; with a fifteen-minute access token that runs several times a day, which is exactly "after a while, and I don't know why". It now answers in three — renewed, rejected, unavailable — and only a 401/403 from the server ends anything. And a refresh whose **reply was lost** had the app retry with the only token it held, which the server read as a leak and answered by revoking the whole family: a *permanent* sign-out for being in a tunnel. The server now honours that retry when the replacement has never been used — nobody received it, which is the tell — and still revokes on a genuine replay. **That last one loosens a security property and is flagged for the product owner**, with a config switch that restores the strict rule. Checked and cleared on the way: the refresh expiry slides, so nobody ages out. **And the screens now keep up by themselves.** Every write announces itself from the HTTP verb — where the classification is free — and every provider that reads server state listens, so adding a word updates My Words *while the learner is standing on it*. Fourteen hand-written invalidations deleted. Error screens say what actually happened instead of "something went wrong", and retry themselves at 2s doubling to 20s and on resume, so the no-connection message clears when the connection does. 465 → 474 Flutter, 145 domain, 403 → 406 API. The harness changed with it: widget tests run at zero mock latency (what `latencyScale` was for) and `stress_navigation` asks for it back, because a test about mashing a tile while a session loads has no subject without it. |
| 2026-09-17 | **The weekly challenge, and twenty notifications instead of three** (ADR-089, ADR-090, ADR-091). The review asked about everything added in the last seven days, so a word added this morning was tested this evening — which measures what is still in mind and reports it as retention, the one thing rule R9 lets this feature produce. A word now **ripens**: seven days, then it is reviewable; it leaves the pool once asked, right or wrong; and words never asked **carry over**, because the words worth asking about are exactly the ones belonging to a week somebody was too busy. Carrying over needs a ceiling or it punishes a missed fortnight, so one sitting is capped at **fifty** and the rest are offered again the next day. A learner's first week has no challenge in it, and the hub card now waits in plain sight with the date on it rather than disappearing — `nextAvailableAt` stopped being always-null. **The bar replaced the count** (ADR-091): "3 of 50" is honest and tells somebody who has just started that they have forty-seven to go, at the moment they are deciding whether to continue. It is front-loaded — the first five words are worth its opening third — and it still arrives exactly full at the last question, because a bar that finishes early is the one lie a learner catches instantly. **And the notifications** (ADR-090): three fixed sentences, each stating a count, twice a day for ever. Now twenty lines, each gated on a fact — a streak only to somebody who has one, a welcome back that never scolds, a level that rose, words one skill from finishing. The rule that shaped it: these fire up to a week later with no network and cannot be corrected, **so a line may only rest on a fact that will still be true when it fires** — anything that looks backwards is restricted to today's slots. Two are pinned against the rotation because their value is the moment they arrive, and the challenge is announced twice at most rather than every morning. Both of those were **found by the tests, not by reading**: the rotation traded "your streak ends at midnight" for the same fact without the urgency, and announced the challenge four times in a week. A third defect too — with one word due the no-repeat window exhausted the list and an ordinary Saturday morning said "open the app". 445 → 459 Flutter, 118 → 145 backend domain, 403 API. |
| 2026-09-17 | **Three changes the product owner asked for, and a migration hazard inside one of them** (ADR-087, ADR-088). **Writing moved behind Spelling**: it is the only skill that asks for the written word unaided, so marking it before Spelling has been demonstrated marks two things at once and the one the learner fails is not the one being measured. The order is configuration and always was — but advancement was *positional*, and every word already in flight was standing somewhere in the old order: one sitting at Writing would pass it, find nothing after Writing, and mature having never spelled the word. Silently, with nothing in the data to say so. Advancement now asks what a word still *owes*, which is correct under any order, needs no migration and takes nothing from anyone — pinned by a test that builds a word under the old order, changes it underneath, and was confirmed failing against the positional version. **The options now follow the band**: Arabic up to A2+, plain English through B2, the dictionary's own register above it. One question, three registers — an A2 learner shown four English definitions is being tested on the definitions, and a C1 learner shown four Arabic words is being asked to translate, which is easier than the word is. The correct answer comes from this service at two bands (the learner's meaning, the lexicon's gloss) and from the generator at only the middle one, where a plain-English line has no other source — the narrowest place to let a model write an answer key, and flagged as such. One language per question throughout, so the fallback pools and the filler pools are paired and a word with no English definition falls back whole. Verified live on all three registers: `river` at B1 came back *"a large natural stream of water"* against *a paved road / a mountain range / a thick forest*, and at B2+ the wrong answers were full dictionary lines with no plain-English answer written at all. **And the Writing instruction is set in English from B1 up** — a server decision carried on the session and derived from what is already stored, applied to the instruction alone so the app keeps speaking the learner's language around it. `reading-v6`, `relevel-v4`. 432 → 442 Flutter, 100 → 118 backend domain, 401 API, 103 → 113 AI service. **Owned**: the AI-service suite had been left red by the previous round's version bump — two assertions never re-run. Fixed, and the whole suite is green again. |
| 2026-09-17 | **The sentence player was speaking the previous question** (ADR-086). Reported from the simulator and reproduced on the first try: on a Listening word question the card drew this question's sentence while the voice read the one before it. Not an audio bug — moving to the next question does not build a new player. `SentencePlayer` keeps its position, its type and no key, so Flutter hands the existing `State` a new `text`, and the `ClipPlayback` built once in `initState` outlived the question it was made for. On a listening test that is the worst possible version of a stale widget: the audio *is* the evidence, and the learner was answering about a sentence they could not hear. The backend was never at fault — `SessionContentBuilder` gives every target-word item its own `audioText` from that word's own context. Both players now rebuild the controller in `didUpdateWidget`, which also silences the old one on the way out; fixed in the widget rather than with a `ValueKey` at the call site, because a key is a promise every future caller has to remember. `_ListeningPlayer` gets it too — its text changes only when the learner changes the level and the passage is rewritten, which is rare and not never. 431 → 432 Flutter tests; the new one was confirmed failing first, quoting the two sentences it had confused. |
| 2026-09-16 | **A real playhead, a clock, and the answer options that could be eliminated** (ADR-082, ADR-083, ADR-084). The clip was positioned at the *sentence*: pausing eleven words in and continuing sent the learner back to the start of the line, and the position read "Sentence 2 of 11", which is a diagnostic rather than a position. The obvious fix — chop the clip into words — was rejected: it gives an exact playhead and turns the audio into dictation, one utterance and one gap per word. Instead `flutter_tts` reports each word as it begins (`willSpeakRangeOfSpeechString` on iOS, `onRangeStart` on Android), so sentences stay whole while playing and a resumed run enters the first sentence part-way, snapped back to a word start. The clock is the playhead in another unit — elapsed and total from one number, so they cannot disagree with the bar — with the speaking rate measured as the clip runs. **Running it on the simulator caught the tuning**: the total fell visibly from 1:59 to 1:40 in the first fifteen seconds because the opening constant was 19% off, so it is now the measured 16 chars/sec and the first correction is smoothed rather than taken whole. Also: the line under the control names the *state* (Playing / Paused / Finished) rather than the next tap — it read "Continue" to someone who had just paused; a new `trackRest` token so the bar shows where the clip ends; both speeds on every word control in the app, not two screens. **And the real one**: a word question's wrong answers were the other target words' meanings, so a session's five questions shared five answers — answer one correctly and it is spent, and the last word was free. The generator now writes three wrong meanings per word from that word's own sentence, matched to the correct meaning's register (`reading-v5`, `relevel-v3`), all-or-nothing at the service boundary, with the old pool surviving only as a top-up. Pinned on both sides and both suites confirmed to fail against the old implementation. Running it also caught two things reading it had not: an English question rendering as `?What does "fan" mean here` because it inherited the Arabic paragraph direction — fixed with `AutoDirectionText`, which follows the text rather than the interface and leaves Arabic options reading right-to-left — and the compact player's restart button wrapping onto two cramped lines, now an icon in its header with the play control taking the full width. **Then the deeper one** (ADR-085): the Listening word question printed the word — `What does "fan" mean here?` — and ADR-081's new control used the word as its button label, so the screen said it twice. That is the exercise inverted: Listening's whole task is that the learner never sees the word, hears it inside a spoken sentence and says what it meant, and printing it hands over the spelling. The question now travels as a key (`LISTENING_WORD_MEANING`) rendered in the learner's language, with the English beside it written the same way so a client that ignores the key is still safe; the play control reads *Play audio*; and no tooltip carries the spelling either, since a screen reader speaks those. Reading is untouched — there the word is on screen anyway. The spelling still appears in the post-answer explanation and on the result screen, where the measurement is over; both are flagged in the ADR as judgement calls. 424 → 431 Flutter tests, 100 backend domain tests. **Unrelated, pre-existing, left alone**: `DailyReminderTests.Both_times_of_day_are_sent_for_every_day_of_the_horizon` fails whenever both of the day's reminder times have already passed — confirmed failing on a clean checkout of main. |
| 2026-09-16 | **The Listening player, three complaints and the bug under them** (ADR-080, ADR-081). The clip no longer starts by itself: the learner arrives on a spinner, and the title added in ADR-066 to name a clip before it is heard was being talked over — so the title is the pause and a single control starts the audio. Pausing used to leave a **replay** face on the button while the behaviour underneath already continued from the interrupted sentence; the icon now states what the next tap does — pause while playing, the ordinary play triangle once paused, replay only at the true end. Underneath both: `flutter_tts` reports a **cancelled** utterance and a **finished** one through the same callback, so the sentence-by-sentence loop heard *I finished listening* as *that line ended* and read the **next line out over the questions** — which for Listening is the answer key. A one-frame window (`stop()` suspends, the loop's continuation runs as a microtask, the widget is not disposed until the next build), never caught because every test asserted only that `stop` had been called. `SpeechService.interruptions` now separates the two and the clip checks it after every sentence; the completion timeout passes `interrupting: false` so a platform that never reports back does not halt a clip that should carry on. That in turn exposed a teardown race — a screen silencing the voice on its way out notifies a `ChangeNotifier` already disposed — so the service refuses work once disposed but still **releases anyone awaiting it**, since a stranded `speakToCompletion` is a conversation waiting for a microphone that will never open. Added: on Listening's target-word questions only, the word can be heard **on its own at both speeds** (`WordPronunciation`) — Listening is the one skill where the word never arrives in isolation, and the sentence around it is deliberately not repeated because that sentence is the test. 404 → 422 Flutter tests; the regression test was confirmed to fail without the fix. Then the same treatment for the sentence beside a question, which pulled the three near-duplicate players onto **one engine** (`ClipPlayback`): they had already drifted — the clip walked sentence by sentence and could be scrubbed, the sentence card spoke its three lines as one utterance with a "slow" button that always restarted it, and only one of them carried the bug above. The sentence card now waits to be asked, pauses and continues, reports its line, goes back to the first, and treats speed as a mode (previously there was no way to be playing slowly *and* pause). `ReplayPlayer` on the result screen is knowingly left on its own implementation — it already does not auto-play — and is the next one to fold in. |
| 2026-09-15 | **Applying one migration to production took four silent failures** (ADR-079), each of which the next migration will meet again. The documented command named `ConnectionStrings__WordOs`, but the design-time factory reads `WordOsMigrations` first — already in user-secrets on any machine that has run the backend locally — so `dotnet ef` migrated the laptop and printed *"the database is already up to date."* True, of the wrong database. Then Neon's default `neondb` is not the app's `wordos`: migrating it replayed all 23 migrations from `InitialSchema` and succeeded, against 8 MB of nothing, while the real database sat next to it with 46 users and 234,359 lexicon rows. Then the `-pooler` host refused the startup parameter needed to assume a role. Then `neondb_owner` turned out not to own the tables — `wordos_migrator` does, and a foreign key to `users` needs `REFERENCES` from its owner; the way through is that `neondb_owner` holds `admin_option` and can borrow the role for one command, handing it back with `GRANTED BY` so the revoke does not remove the *original* grant. And the one that fails at runtime rather than at migration time: `ALTER DEFAULT PRIVILEGES` was attached to `neondb_owner` while tables are created by `wordos_migrator`, so **every new table reaches `wordos_app` with no privileges** and 500s the first time a learner touches it. `WordOsDbContextFactory` now prints `host/database/role` before touching anything — one line, which caught three of the four on sight. A probe that appeared to confirm the fix had not: `/password/forgot` with an unregistered address returns `202` without ever reaching the new table, so verification now uses a registered email and checks for the row. Password reset is live on production, the code row stored Argon2id-hashed, and the role membership restored to exactly as found. |
| 2026-09-15 | **Forgotten-password recovery** (ADR-078) — a six-digit code by email, which the project had no way to send: no SMTP, no provider, no key. Brevo, chosen because it verifies a single *sender address* rather than a whole domain, behind an `IEmailSender` that makes the provider a class rather than a refactor. A code rather than a link: deep links need platform plumbing and break when mail is read on a different device from the app. Six digits is a million possibilities, so three limits bound it and each closes a hole the others leave — 15-minute expiry, five attempts per code, and one live code at a time (otherwise three taps mean fifteen guesses). Stored Argon2id-hashed, not SHA-256, because a million SHA-256s is an eye-blink; affordable only because nothing looks a code up *by its hash* — redemption finds the row by user and verifies one candidate. The property that shaped the rest: neither endpoint may say whether an address is registered, **including when the provider is down** — only a registered address causes a send, so an error that surfaced would be the oracle. Every reset failure is one answer, and an unknown email still pays for a verification so the timing does not differ. The reset returns no tokens and revokes every refresh token. Backend: new `password_reset_codes` table + migration, 12 integration tests. Mobile: two-step screen on one route (the second step needs the first step's email), the router guard exempted so a locked-out learner can actually reach it, mock-backend simulation of all of it, 6 widget tests. Full suites green — 400 API, 94 domain, 410 Flutter — except the pre-existing `DailyReminderTests` horizon failure, still untouched. |
| 2026-09-14 | **The health check was the hosting bill** (ADR-077). Neon reported 80 of the month's 100 compute-hours used by the 14th, and none of it was learner traffic: a serverless database bills the time it is *awake*, suspends after 5 minutes idle, and `/health/ready` — which opens a real connection, on purpose — was being probed every 5 minutes by cron-job.org *and* by Render's own health check, because `docs/09-DEPLOYMENT.md` recommended exactly that in §4 and configured it in §3. `0.25 CU × 324 hours = 81`, which is the number Neon showed. At that rate the allowance dies on the 17th of every month and the app stops. Fixed in both halves: the deployment guide now points the keep-alive at `/health/live` (no connection, 10-minute interval) with a separate hourly monitor on `/health/ready`, and the service itself now throttles the real check to once per `Capacity__ReadinessDatabaseCheckSeconds` (one hour by default, `0` to ask every time — rule R3). Only *successes* are cached, so a database coming back is seen at once, and the response carries `databaseCheckedSecondsAgo` so a cached `ok` is never mistaken for a fresh one. Documentation alone would not have held: the guide already had `/health/live` and argued against it. Five unit tests pin the properties that matter — a burst costs one round trip, the window really does expire, failures are not remembered. Unrelated and pre-existing: `DailyReminderTests.Both_times_of_day_are_sent_for_every_day_of_the_horizon` fails on a clean tree (expected 7 days of reminders, got 6), untouched here. |
| 2026-09-13 | Two changes the product owner asked for. **The dictionary stopped being a gate** (ADR-075): a learner may now add a word the lexicon has never heard of, writing the meaning themselves. The lexicon is a machine join of WordNet and two CEFR lists and it has holes — `deepfake`, `microservice`, `doomscroll` — and the word somebody most wants to add is disproportionately the one that fell down one. The three facts a word needs to enter the pipeline (level, part of speech, English definition) now come from the meaning checker when the lexicon cannot supply them, and the checker answers a second question first: *is this English at all*. Unlike a contested meaning, that refusal cannot be overridden — nothing downstream can teach `asdfghjkl` — so instead it hands back the spelling it thinks was meant, one tap from being tried. A word the lexicon *does* hold is never re-judged, pinned by a test where the stub checker denies everything and the dictionary entry still goes in. R2 holds throughout: the part of speech is filtered through a fixed list and the band through the CEFR ladder, so `gerundive`/`Z9` reaches nothing. Verified against real Gemini: `deepfake` = `تزييف عميق` saved as noun/C1 with a real definition, `asdfghjkl` refused as *"مجرد سلسلة من الحروف المتجاورة على لوحة المفاتيح"*, `recieve` refused with `correctedWord: receive`, `microservice` = `طاولة` refused on meaning. **And daily reminders** (ADR-076), local notifications with no Firebase and no push: two a day, morning and evening. The hard part is that the phone fires them offline with the app closed, so nothing can be counted at the time — the server therefore computes a week of them in advance, one per slot per day, each carrying the count that will be true *at that moment*, and the phone only schedules and translates. A word waiting out a spaced gap is `NOTHING_DUE` on Tuesday and `WORDS_DUE` on Thursday in the same response. Three message kinds, because "you have 0 words ready" is the wrong thing to say both to somebody who never started and to somebody who finished yesterday. Wall-clock times so "morning" means the learner's morning; past slots dropped at both ends; every refresh replaces rather than appends; cancelled on sign-out; a switch in Settings. 404 Flutter tests, 384 backend API + 94 domain, 103 AI-service. |
| 2026-08-23 | A conversation now always ends on a goodbye (ADR-070). It ends for two reasons — every word used, or the turn limit — and only the first had a closing turn; the second just stopped, with the tutor's last line left as "try to use the word …" and the result screen over the top of it. The learner who hits that path is the one who never managed a word, so the conversation they got wrong was also the one that ended mid-sentence. Both endings now ask for the closing turn, and it is told which words were missed precisely so it does not congratulate them on those — while being forbidden to list them or apologise, because the evaluation explains that afterwards in Arabic. Also audited every prompt for the interests rule: they appear in exactly two, both now open with *natural use comes first* and rank interests last, with a test that neither can lose it. And session persistence, reported as broken, was pinned instead: a test signs in, discards the entire widget tree, boots the app again against the same keystore and asserts the hub — no sign-in form. 369 Flutter tests, 443 backend, 96 AI-service. |
| 2026-08-23 | Speaking (ADR-069). The tutor was being handed the remaining words as bare strings, so shown `can` it could not tell the modal from a tin and asked a learner interested in technology what a computer can do — a question the word cannot answer. The English definition and part of speech now travel with each word and the prompt is told to read the sense before writing the question; interests moved to the foot of the prompt as lowest priority. Verified live: the same setup now produces "Do you ever buy a cold drink or food in a can when you are at the grocery store?". Then dictation: a pause restarted the transcript and a long answer overwrote itself, both because every recogniser closes its session on silence or after a minute and reopens it empty, while this service kept only the latest result. Turns are now assembled from segments — a final result is appended and the session reopened — with the learner's intent held separately from the platform's session, `cancelOnError` off so a transient error costs a few words rather than the turn, and reopening bounded at forty silent restarts. And closing the microphone now opens a review: the transcript in a text field with *Record again* and *Send*, so a misheard word can be fixed before anything is sent or any AI call spent. Five dictation tests and two review tests. 368 Flutter tests, 442 backend, 94 AI-service. |
| 2026-08-23 | Passages are now *built* rather than merely written, and Listening caught up with Reading (ADR-068). From B1 up the prompt asks for the shape an exam passage actually has — an opening that states the subject, body paragraphs each led by their own topic sentence, a close that lands it, and visible joins; below B1 a plainer rule, because eighty words with a thesis and a conclusion is a parody rather than a beginner's text. Paragraph starts travel as indexes beside the sentences, never as blank elements inside them, which would have shifted every target-word index. Measured: A1 one paragraph, B1 four, C1 and C2 six, coverage and timing unchanged. Listening then gained the title, choose → تحقق → next, and the recording reachable from the questions — refused earlier on the grounds that replaying hands over the answers, allowed now because a question you cannot re-listen to is a memory test. And a scrubber: TTS has no playhead, so the clip is spoken sentence by sentence and those boundaries are the seek points — drag anywhere, jump to either end, and switching to the slow voice re-speaks the current line instead of restarting. 361 Flutter tests, 442 backend, 94 AI-service. |
| 2026-08-23 | Reading went slow the moment its passages were sized properly, and changing level began failing with "the passage could not be rewritten" (ADR-067). Two costs, both from the extra length: one call was being asked for a 430-entry glossary — 43 seconds and 18,000 tokens for it — and the repair batches were running one after another for no reason, since each asks about a different set of words. Worst case they composed to 77 seconds and crossed the backend's AI budget. Passages over 260 words are now written without a glossary at all (the schema drops the field, so the model spends everything on the prose) and the batches are dispatched together on a thread pool. Re-telling B1 → C2 went from 43–77s to **22s**, a fresh C2 from 45s to **21s**, and generation time is now roughly flat across the whole ladder — the part that grows with length is the part that runs in parallel. Timeouts came back down with it: AI budget 80s → 60s, client 120s → 90s. Zero unanswerable taps throughout. |
| 2026-08-23 | Reading passages resized, re-aimed and titled (ADR-066). Length was set in sentences from a table checked against nothing — thirteen at C2 — so it is now measured against what public examinations actually use (A2 Key caps a text at 230 words; B2 First's Part 5 runs 500–600; C1 Advanced's paper is 3,000–3,500) and asked for as a **sentence count**, because a model asked for 720 words returns 361 and asked for 29 sentences returns 29. The prompt no longer opens with the learner's interests: the target words and a natural-use rule come first, interests are marked lowest priority, and the model is told a passage on the wrong subject is fine while one that misuses a word is not — verified on the reported case (`can` the tin, interest `technology`), which now yields a lunch scene rather than a forced paragraph about programming. The generator also writes a title, carried through a new `ContentTitle` column to a heading above the passage. Three ceilings moved with the length, each measured first: the glossary column (a C2 passage needs 30,000 characters of it), the repair pass (now batched — one capped call left 227 unanswerable taps at C2), and the AI budget 25s → 80s with the client's 90s → 120s, since a C1 passage measures 35 seconds to write. Sweep over all eleven bands, two topics each: 84 words at A1 to 765 at C2, zero unanswerable taps anywhere. 442 backend tests, 94 AI-service, 354 Flutter. |
| 2026-08-23 | Tapping a word in a Reading passage was reported as giving the right meaning at some levels and a list of dictionary senses at others (ADR-065). The plumbing was sound end to end — prompt, AI service, backend, storage and client all carry the glossary, and the re-tell path carries it too. What was missing was any guarantee: nothing between the model and the learner ever counted the glossary against the passage, so a flash-lite answer that glossed the interesting words and skipped `was`/`before`/`quiet` shipped exactly like a complete one, and every skipped word became a six-sense lexicon lookup. The service now tokenises its own passage with the client's word rule and asks once more for the words it left out, by name and in their sentences; a failed repair returns what it has rather than dropping the learner into the fallback, which has no glossary at all. Five new tests, and `tools/glossary_coverage.py` measures every level and exits non-zero on any unanswerable tap. A second defect surfaced in the same area: passage length knew only the six whole bands, so all five `_PLUS` levels fell through to the default — an A1+ learner was reading a B1-length text. Then the same section was tested on a device and reported broken three ways — a four-sentence "B1" passage, re-levelling refusing to work, and `all` answering with every meaning it has. All three were one fact: the AI service was down (no key locally), so every generation took `FallbackContent` — which ignored the level and carried no glossary at all. The fallback now carries a hand-written glossary covering every word of its own fixed sentences, scales its length with the level, and no longer splices the lexicon's English definition into the passage where nothing could gloss it. Three backend tests, one of which walks all eleven bands over real HTTP and asserts the passage's words and the glossary's words are the same set; the AI test double now glosses whatever it wrote, because a stub that glossed three words let the suite pass on a passage most of whose taps failed. Verified against the real model once a working key was in place: 33 passages across all eleven bands, three topics each, **zero unanswerable taps** — with the repair pass firing on 17 of 34 generations, short by one to four words each time and closing every one. Half of all passages would otherwise have shipped a hole, which is exactly what "works at C2, not at A1" looks like from a device. Then walked on the simulator against the live local stack: a practice passage generated for real (the repair pass firing on that very request — 98 entries, 0 unglossed), `Modern` answering **حديث [صفة]** and `automate` answering **أتمتة [فعل]**, the level changed B1 → C2 and the passage re-told with its glossary intact, then choose → تحقق → التالي and the book icon back to the passage and back to the same question with the choice still selected. 442 backend tests, 88 AI-service tests. The eleven-level sweep against real Gemini is still to run — the local `.env` has no key. |
| 2026-08-23 | Two Reading changes from the device, both client-side (ADR-064). Answering is now choose → *Check* → *Next*: a tap only selects, so a mis-tap no longer spends the attempt, and the choice survives a failed submission — the retry is pressing Check again. And the passage is reachable from the questions: a book icon in the app bar reopens the text and *Back to the questions* returns to the same question, with the level still locked because the answers belong to that passage. Deliberately Reading only — Listening shares the screen and replaying its clip mid-question would hand over the answers. No backend or contract change. Three existing walkthroughs had encoded the one-tap flow and were updated; two new tests pin the new one, including that no verdict appears before Check. 354 Flutter tests. |
| 2026-08-20 | Deployment, for Neon + Render on their free plans (ADR-062). Sizing measured first: the published API is 160 MB idle, 192 MB under a 100-concurrent burst at 5,166 req/s, and the AI service adds ~40 MB — ~232 MB of Render's 512. Both services share one container, which saves half the free instance-hours and puts the Gemini key on loopback instead of behind a public URL. Startup migration was tried and PostgreSQL refused it, correctly: the service connects as a role with no DDL rights, so migrations stay a command run from a developer's machine before each deploy. Two mistakes caught by checking — the config section is `AiService` not `Ai` (binds to nothing, empties the service token, no startup error), and `curl` is absent from the runtime image. The image itself is unbuilt: there is no container runtime on this Mac, and the guide says so. |
| 2026-08-20 | Database reset for the MVP (ADR-061). All 193 accounts deleted — every one was test data from feature work, load tests and end-to-end runs, and all of it was distorting the dashboard. Deleted by deleting the accounts rather than the tables, which also proved the cascades: seventeen tables emptied themselves and none was left behind. The lexicon was untouched (234,359 entries — reference data nobody owns) and a pg_dump taken first, outside the repository. One new Owner, registered through the API so the password is Argon2id-hashed and the skill rows are seeded, then promoted with SQL because there is deliberately no client path to Owner — the registration returned `role: USER`, which is the guard working. Its password is in no file in this repository. Verified: signs in, reaches every admin endpoint, refused on a wrong password, dashboard reads zero. |
| 2026-08-20 | Removed the debug backend banner from the sign-in screen (ADR-060). It was added when an Xcode build silently fell back to the mock and looked like a working app, but it is the first thing anyone sees and a URL above the password field is developer furniture in a learner's way. `./wordos status` answers the same question better, and warns when the configured address is no longer this Mac's. Release builds never showed it. 280 Flutter tests. |
| 2026-08-20 | Two small things in Speaking (ADR-059). The microphone had one exit — tap to start, tap to send — so a learner who fumbled a sentence had to send the fumble and let the tutor answer it. A bin now sits beside it while there is something to throw away: it cancels rather than reads, sends nothing, spends no AI call, and offers the microphone again. And the end-of-conversation summary was written *about* the learner — "The learner successfully used both target words" — because the prompt never described that field at all, while the per-word feedback beside it had been second person since ADR-048. Now specified, and the rule stated once for the whole prompt: everything the learner reads is written to them. Verified live in Arabic. 94 + 337 backend, 280 Flutter. |
| 2026-08-20 | Three placement-test reports from the device turned out to be one bug (ADR-058): the listening clip played over the next question, the microphone stayed open into it, and the previous written answer was still in the box. The sessions had all of this fixed long ago; placement had never received any of it, and nothing on that screen was ever told a question had ended. Now every transition — start, answer, finish, leave — stops the voice and cancels the microphone, and each question is keyed by its item so it builds its own field: one key resets the text, the microphone and the typing toggle together, because they share the State it replaces. Disposal was missing altogether — the screen held no reference to either service. A fourth report after the first fix closed the last of it: a transcript already in flight when the microphone was cancelled still arrived, and landed in the next question — visible only on a spoken one, because that box renders what the screen holds rather than a controller of its own. The answer handler now knows which question it was built for. Four tests, each verified to fail when its own fix is removed. Two test faults found while writing them: a walk that tapped "the first tappable thing" was answering the play button on listening questions, and an earlier registration test typed the phone number into the password box, so it passed for the wrong reason. 277 Flutter tests. |
| 2026-08-20 | The app wears its own mark now (ADR-057). The W on the sign-in screen is the launcher icon on every platform — fifteen iOS sizes, five Android densities, the web icons and favicon — and the iOS launch screen, so the first frame is the brand instead of a white flash. Generated from the widget itself by a tool run under `flutter test`, because any other route means a second copy of the logo that drifts from the first; kept in `tool/` so an ordinary test run does not rewrite twenty-five files. Three things the first attempt got wrong, all caught by looking at the output: the glyph rendered as a white rectangle (a test binding has no real font, so the W is a stroked path now), every file came out 800×600 (the capture is clipped to the test surface), and the encode hung until it was wrapped in `runAsync`. The label beside the icon read `wordos`/`Wordos`; it reads WordOS. Verified by building and reading the icon back out of `Runner.app`. |
| 2026-08-20 | My Words now says what each word *is* (ADR-056). Since every inflection became an entry of its own, a list could hold `go`, `went` and `going` with nothing to tell them apart — and `book` the noun beside `book` the verb. Each entry now shows its part of speech and, when it is an inflection, which form: *فعل · الماضي* for `went`, *اسم* for `book`. The form travels as a key and is said in the learner's language; a plain word carries no form label. Checking rather than assuming found a real defect: the label table covered the spelled-out names but the importer writes short codes — `prep`, `det`, `aux`, `modal` and four more, 167 rows in all — so a learner who added `can` was shown the raw word "modal" inside an Arabic interface. Every stored code is now translated, with the short and long spellings agreeing. Eight Flutter tests, three rendering the tile and asserting what a person reads. 94 + 337 backend, 274 Flutter. |
| 2026-08-20 | Settings gained **Contact support**: one tap into WhatsApp at +91 7558973719 (ADR-055). It sits beside the message box rather than replacing it — feedback is for something that can wait and be read later, this is for a learner who is stuck now. Uses the `wa.me` https link rather than the `whatsapp://` scheme, so it opens the app when installed and the browser when not, and needs no iOS entitlement. The number is a client constant: a chat link needs no server, and routing it through configuration would only mean the button fails when the network does. If the launch fails the number is shown, selectable and forced left-to-right so it does not read backwards in Arabic. Four tests, including one that mocks the platform channel and asserts the exact URL handed to the phone. 266 Flutter tests. |
| 2026-08-20 | A phone number is now required to create an account (ADR-054). Feedback is only as useful as the Owner's ability to answer it, and an optional field meant a bug report could arrive from someone nobody could reach. Enforced at the form, the endpoint and the domain — a future caller cannot create an unreachable account by forgetting. Checked on the digits rather than the input: "()- " is punctuation the field permits, contains no number, passed the shape check and reached the domain, which threw and produced a 500; it is a 400 naming the field now. Existing accounts are untouched — 102 of them have no number and sign in exactly as before. Sixteen fixtures across both suites had to start supplying one, which is the proof the rule is enforced. 94 + 330 backend, 262 Flutter. |
| 2026-08-20 | Learners can now reach a person, and the Owner can reach them back (ADR-053). There had been no way to report anything at all — no address, no support screen — so a learner who hit a bug could only stop using the app, and the reason would never be known. Settings gained a "Message the team" card; the dashboard gained a Feedback tab showing what was written, who wrote it, their email and phone, and the build it came from, unhandled first. Marking a message handled is reversible, because an Owner reading a long list will mark the wrong one eventually. Learners write and can never read — there is no call that returns feedback to a learner, so no client change can leak one learner's words to another. The text is stored as written, rendered as text and interpreted by nothing, bounded at 4 000 characters on both sides and stripped of the NUL PostgreSQL refuses. Contact details also went onto the learner's own page, tap-to-copy, for gathering numbers for a group. Verified live in Arabic, with 403/401/400 on every path that should refuse. 94 + 326 backend, 260 Flutter. |
| 2026-08-20 | Audited every figure in the Developer Dashboard against independent SQL, after "24 sessions · 11 passed · 4 failed — those don't add up" (ADR-052). They never could: sessions are sessions and the other two are words. Most of the dashboard was exact to the row; five things were not. First-attempt accuracy divided words by attempts, reading Speaking as 67% where the answer is 86%. Owner accounts sat in every numerator while the denominators counted learners — 114 of 392 skill decisions were a developer's own testing reported as how the audience is doing, and the two screens disagreed about the word "learners" (180 against 185). The learner list read "0 sessions" for everyone because the server never sent the field the client drew. "Last active" was last *login*, so 54 accounts that had done real work showed nothing. And "today" was a UTC day: six words added after local midnight reported as zero. All five fixed, units now stated on screen, the day boundary configurable (+3 default), and the typical session reported instead of a mean that 11 resumed sessions had dragged from 16 seconds to 45 minutes. Re-audited afterwards: every figure matches SQL and fifteen cross-screen consistency checks pass. 94 + 317 backend, 259 Flutter. |
| 2026-08-20 | Capacity, measured rather than assumed (ADR-051). Asked whether the service survives a real audience, `ab` answered no: at 200 concurrent readers PostgreSQL ran out of connections — one instance may claim all 100 by default — and learners got 500s. Behind it, three more: Argon2id at 19 MiB a time made sign-in a way to exhaust the machine, a slow Gemini minute would have taken down endpoints that never call it, and the AI service kept its token counts in a module global that two concurrent requests overwrite, quietly corrupting the experiment's own measurement. Now every ceiling is explicit and configurable: a bounded pool with transient retries, one hash per core with an asynchronous queue, a shared cap on AI calls in flight answered by a fast 503 with the session untouched, bounded Kestrel, and free capacity reported on the readiness probe. After: 1 000 concurrent readers, 0 errors, 5 490 req/s, slowest request 291 ms; sign-in tail latency halved. Six tests pin the properties — including that waiting for a hash does not hold a thread, which the first attempt got wrong and which halved throughput. 94 domain + 312 API tests, 258 Flutter. |
| 2026-08-20 | A Speaking session announced two words and then asked about twelve (ADR-050). It looked like a corrupted developer account; the account was fine and the session record was correct — the *turn* re-read the whole Speaking queue instead of the words the session was opened for, so every word parked at that skill joined the conversation, including ones already passed and ones added while it was open, which ADR-048 says must wait. The turn now reads the session's own record like every other caller. Beside it, a second gap: the tutor was handed bare words, so it could not ask a question that needs a past tense, and when a learner reached for `went` and said `go` all it could say was "try to use the word went". It is now told what each remaining word is (ADR-047) and names the step that was missed — "Almost — I need the past tense: 'went'" — staying on that word instead of correcting at length. Verified end to end on a new account against real Gemini: warm-up, greeting, the form repair, both words passing, a closing with no further question, and per-word Arabic feedback. 94 domain + 306 API tests, 258 Flutter. |
| 2026-08-20 | Speaking now hears the word the way a teacher would (ADR-049). A turn counted a word if the transcript *started with* it anywhere, which said yes to `booking a flight` and `the bookshop` and moved the learner on from a word they had not used — and still asked again for `book` after they answered "three books", which to the learner is the app not listening. A word now counts as a whole word, and a plain noun's regular plural counts as the word, decided from the same shape fact the passage checks before it writes one (ADR-047). Everything else stays a different word: `mice` is not `mouse`, `researched` is not `research`. The fix surfaced a crash underneath — a learner holding `book` twice, the object and the verb (ADR-046), broke the turn with a duplicate key, because a transcript cannot tell two senses apart; one spelling is now one thing to say, and both senses move on together. Verified live against real Gemini: `booking` ignored, `books` accepted, `go` did not pass `went`, `went` did. A shared-database assumption in an unrelated lexicon test was corrected while proving it. 94 domain + 303 API tests. |
| 2026-08-20 | Speaking now ends in coaching rather than a verdict (ADR-048). The end-of-conversation evaluation always produced, per word, what the learner said and what they should do about it — and all of it was used for pass/fail and then thrown away, so what reached the learner was a tick or a cross. Each word now returns with what happened, why it was wrong when it was, that it comes back another day, their own words quoted, and one English sentence to copy — required, because a learner told what was wrong and not shown what right looks like has been marked, not taught. Underneath it, the turn count stopped depending on the model: the transcript settles whether a word appears, and the model is asked only whether it was *named* rather than used. Session rules pinned by test: adding words mid-conversation does not fork a second session, and a completed one gives way to the next. 386 backend tests, 258 Flutter. |
| 2026-08-21 | Exception handling, end to end, from the learner's side. Audit first: the API can answer with **46 error codes and the app localized 17**, so 29 of them reached an Arabic learner as an English sentence — which ADR-035 already says reads as a crash. Worse, several screens bypassed the lookup entirely and printed the server's text verbatim, and the session screen printed `e.toString()` — a Dart error message, in English, occasionally quoting the data that broke it. All 46 are now said in both languages, plus the twelve transport codes the client raises for itself, and **every** display path goes through one table. Three structural fixes behind the wording. **Twenty-three catch sites handled only `ApiException`** — but `fromJson` throws `TypeError`, which slips past all of them, so a response this build did not expect left the sign-in button spinning for ever with nothing on screen; they now absorb anything via `ApiException.from`, which also strips the internal text. **A refused refresh cleared the tokens and nothing else**, so `isSignedIn` stayed true, the router kept the learner on a screen where every request 401'd, and nothing explained why; the API layer now raises a signal the session controller acts on — signed out, sent to the form, told their session ended. **An error thrown inside `build`** showed Flutter's red or grey screen; release builds get a plain bilingual panel instead. Retry is offered only where pressing it could change the answer — `SESSION_STARTING` is a 409 whose whole meaning is "ask again", and it was the one refusal telling the learner to retry with no way to. Also found by asking what the API would refuse: the sign-in form required six characters where `RegisterRequest` requires eight, so a seven-character password passed the form, was refused by the server, and came back naming no field. 72 new tests, including one that fails if a future error code is added to the backend and not to the app. 352 Flutter tests. |
| 2026-08-21 | Full-service audit, then the ten defects it found (ADR-063). The headline three shared one shape — a rule enforced by a look rather than a lock. **Starting a session forked under concurrency:** four simultaneous starts made four sessions and four Gemini calls, 14,366 tokens where 3,679 was the requirement, and the existing test for "resumes rather than forks" passed only because it was sequential. The row is now claimed by a filtered unique index *before* the content is generated, so the losers spend nothing and receive the winner's session; measured after, six concurrent starts give one session and one call. **`abandon` on a finished session deleted it** — the one route that skipped `LoadSessionAsync`, so it alone skipped the `IsComplete` check; word outcomes survived but the comprehension score, token cost, prompt version and level used did not, which is the measurement this experiment runs on. Now 409. **The AI fallback never reached anyone:** backend timeout and Flutter receive timeout were both 90s, and with the AI hung the server was measured answering at 90.08s against a client that gave up at 90.00s — the learner saw a timeout instead of the degraded lesson the server had carefully built. Backend budget is now 25s (measured: 25.03s, fallback delivered). Also: `complete` no longer fails words it never asked about (eight came back `FAILED` with zero attempts), practice sessions stand aside for real words and expire after 24h but are kept when nothing is due, unique-violation races answer 409 instead of 500 (six concurrent registrations: one 200, five `EMAIL_TAKEN`), `?page=2147483647` no longer overflows to a 500, and EF's per-statement SQL logging is off in production (744 KB of log from a handful of requests). The Python service gained its first tests — 82 of them, with an autouse fixture that fails any test reaching the provider for real, added after the first draft sent a live request to googleapis.com. `AI_SERVICE_TOKEN` is now required at startup: unset, it did not weaken the check, it removed it. Two of the fixes bit back and were caught by their own tests: the mid-build cleanup deleted sessions that were still being generated (one start in six answering 500, invisible except under full-suite load), and the conflict path handed the losers the winner's row before it had any content — five of six simultaneous starts received an empty session. Both now answer `409 SESSION_STARTING`. Final live check: six simultaneous starts, one session, one Gemini call, five honest retries, and a retry a second later returns the finished passage. 345 backend tests, 280 Flutter, 82 Python. |
| 2026-08-20 | Reading and Listening are now told what *shape* each word may take (ADR-047). Once a form is a vocabulary item of its own, "use this word" stopped being a complete instruction: a learner practising `played` as the participle is learning "I have played", and one who added `mouse` has not been taught `mice`. Each target word arrives with its shape — use the form exactly, or use singular-or-plural when the plural is just an `s`. Whether a plural is regular is looked up in the lexicon rather than guessed, and the form is read back from the sense id rather than stored twice. Active words reused in a passage follow the same rule. Spelling is deliberately untouched: it asks for the word exactly as added, because there the spelling is the question. Verified against real Gemini — "have played", "a physical book", "a small plastic mouse", no `mice`; across three runs `books` appeared once and `children` never. 383 backend tests. |
| 2026-08-20 | One spelling, two things to learn (ADR-046). For most verbs the past and the participle are the same word — `played`, `said` — and a single entry let a learner practise one without choosing which. Both roles are now offered, each labelled in both languages and carrying that label into the search list, the vocabulary, the spelling clue and the definition the AI is given: a writing answer of "I have played football since I was a child" comes back judged as correct use of the perfect tense. The 35 verbs where only one role is real are enumerated by hand — `beaten` is never the past of `beat`, `ran` never the participle of `run` — because the missing form is the base and the data cannot say so. The importer also learned to remove what it no longer produces: it upserted by sense id and never deleted, so the first, wrong labelling of `beaten` survived its own correction. Words a learner has added are never removed. 216,208 → 234,359 rows. 373 backend tests. |
| 2026-08-20 | The dictionary held `go` and not `went` (ADR-045). WordNet is a lexicon of lemmas, so every form a learner meets in a real sentence was unreachable. Each form is now an entry of its own — addable, schedulable, practisable — labelled with what it is in both languages. The rule the product asked for is drawn precisely: forms that look different are words (`went`, `gone`, `going`, `mice`, `children`, `women`, `lunged`), a plural that is the word plus `s` is not (`books`, `cities`). WordNet's own `form` lists supply the irregulars, rules supply the regulars, and two short authored lists cover the ten verbs whose past is the base — reading the dataset's silence as "regular" would have invented `readed` and `costed` — and the three plurals it misses. Past and participle are told apart by two patterns that settle 100 of 132 cases, and nothing is guessed for the rest: the first cut shipped `went` labelled as the third form. 175,778 → 216,208 rows. 367 backend tests. |
| 2026-08-20 | Checked that the level control on a conversation does what it claims, and found the low end did not (ADR-044). The register moved with the band, but an A1 learner was still hearing "run the same lines of code many times until a condition is met" — B2 vocabulary in a short sentence. Each band now carries its own description into the prompt instead of being named. Measured on the same moment: A1 went from 38 words to 16 ("Do you need to repeat the code in a loop?"), C2 from 48 to 62 with the vocabulary to match. Live mid-conversation, dropping C2 → A1 changed the very next line. Also confirmed the spelling space tile: it appears for `alarm clock` and not for `project` or `hook`. |
| 2026-08-20 | Spelling stuck on "Loading…" for ever, while the server answered that same request in five milliseconds (ADR-043). The session had been answered through but never closed, so it was resumed with no next item and the screen waited for a question that did not exist — the state any learner reaches if the app dies between the last answer and the result screen. It could not recover either, because completing it returned 500: a word had moved on to Writing, and the domain rightly refuses to apply a Spelling result to it — but throwing left the session open to be resumed and fail again for ever. Now: a session with nothing left to ask finishes itself, a missing item offers Finish instead of a spinner, a superseded word is skipped and marked rather than thrown, and `_start` catches everything rather than only `ApiException`. Verified on the stuck account. 324 backend tests. |
| 2026-08-19 | Two from the device (ADR-042). A conversation ended on "try to use the word loop" one line after the learner used it — the reply is written in the same call that judges the turn, so it always reflects the list as it stood before they spoke. When the last word lands the closing turn is now asked for properly: one extra call, once, with an empty list, and the learner hears what they did well instead of another question. And a two-word entry could not be spelled: the letter pool stripped spaces, so `alarm clock` offered every letter and no way to put the gap in. Spaces are tiles now — drawn as a space bar, excluded from the decoy count — and spelling is judged on the letters rather than the spacing. 229 API tests. |
| 2026-08-19 | Speaking, two more from the device (ADR-041). A learner who said "I want to become a software engineering" was asked for `become` again: the turn-level rule wanted words used "naturally and correctly", so a grammar slip stopped the conversation advancing — reproduced three times out of three. Moving on is now about *use* alone; an attempt counts even when it is wrong, and how well it was used is still judged once at the end, where that same sentence passes. And the tutor names the word again at the end of every practising turn, which ADR-040 had made conditional — a learner cannot see the word list. The closing turn became its own prompt after a model with an empty list invented a word and asked the learner to use `obstacle`. 317 backend tests, 258 Flutter. |
| 2026-08-19 | Speaking flow checked against the specified behaviour, end to end on the real stack. Confirmed as specified: per-word progression during the conversation, and a verdict of used + right meaning + understandable + no grammar breakdown → pass, wrong meaning or major grammar → that word alone returns to Speaking after the gap, with ordinary slips ignored (§32). Two defects found while checking. A learner answering in their own words was not counted when the tutor had used the word first — the anti-echo rule was too strict, and "I put a hook on the line to catch fish" scored nothing. And a word the session had recorded as used could still be failed at the end as *never used*; whether it was used is a fact recorded turn by turn with the sentence in hand, so the evidence now answers that question and the judge answers only how well. Judge stability measured over five runs on one transcript: four good words passed every time, the nonsense sentence failed every time. 317 backend tests. |
| 2026-08-19 | Speaking, from a real conversation on the device (ADR-040). The tutor asked "What do you want to become when you finish your English studies? Try to use 'hook' in your answer" — a career question with a piece of metal bolted on, and no honest answer. The tutor now works backwards from the word to a situation where a person would say it, and changes the subject when the current one cannot carry it; interests choose between the situations a word could live in rather than forcing one. The second failure was underneath: the learner's request to *change the topic so I can use hook* contained the word, and the turn-level check was a substring search, so the word counted as used and the tutor never asked again. Turn verdicts are now the AI's observation verified against what was actually said, kept on the session instead of recomputed. Verified on the same exchange against real Gemini: it now moves to fishing, and `hook` stays in the remaining list. 316 backend tests. |
| 2026-08-19 | Device build was silently running on the mock backend. `--dart-define` values reach Xcode through `Generated.xcconfig`, which Flutter rewrites whenever it builds — including when Xcode runs the build — so pressing Run dropped them and `WORDOS_MOCK` fell back to its default of true. The failure was invisible: the seeded demo account signed in and a real account was refused as "wrong email or password". The device defines now live in `ios/Flutter/Debug.xcconfig`, which is checked in and never regenerated (verified: a bare `flutter build ios --debug` with no defines at all still resolves them), and debug builds show which backend they are pointed at on the sign-in screen. Release is deliberately untouched — it sends tokens over TLS or not at all. |
| 2026-08-19 | Two device reports, same shape — something the learner had was quietly gone (ADR-039). Tapping a word gave a dictionary meaning instead of its meaning in the sentence, but only after re-levelling: the generation prompt demands a gloss for every word a learner might tap, while the re-telling prompt *paraphrased* that as "a full glossary" and returned 4 entries for a 27-word text. The rule is now written once and shared — measured after: 94 of 120 words glossed on generation, 68 of 105 on the A2 re-telling. And Speaking said five words were due but opened with none: a session's words were recovered from its items, and a conversation has no items, so leaving and returning gave an empty screen for ever. A session now records its own words, every caller reads that one record, and a session that can only come back empty is replaced rather than resumed — which healed the account that already had one. 220 backend tests. |
| 2026-08-19 | Level control, finished (ADR-038). Two complaints about one thing: a level changed inside a session did not show in Settings — the server had written it through all along, but the client renders levels from the cached profile and nothing re-read it — and Writing had no control at all. The client now refreshes the profile after any in-session change, so Settings and the Hub update the moment the learner looks. Writing gained the control, and its level is what the *rewrite* follows: the learner's own sentence comes back as a writer at their band would put it, verified against real Gemini at A2/B2/C1 on one sentence, and titled "Your sentence at B2" rather than anything resembling a correction. Writing re-levels like Speaking — no passage to re-tell, so nothing already done is regenerated. 255 Flutter tests, 311 backend tests. |
| 2026-08-19 | Developer Tools regained the time skip, this time against the real backend (ADR-037). Two days between skills is what the product measures and what makes it undemonstrable — five skills took over a week — so the Owner can now bring a learner's waiting skills forward from that learner's page. It moves scheduled dates only: passes, failures, attempts and sessions are untouched, because history is the evidence the experiment runs on. Written to the activity log as `ScheduleAdvanced`, Owner-only twice over (refused even for a learner's own schedule), and clamped to 1–30 days. Verified against the real stack: Writing answered `NO_WORDS_DUE`, one skip, and the same account started a four-word Writing session. |
| 2026-08-19 | Documentation consolidated into a final version. New `08-FINAL-SPECIFICATION.md` describes the finished application end to end — every section, flow, rule, level, AI behaviour and setting as it actually behaves — and the index now names it as authoritative for behaviour, with the plan and phase documents kept as the record of intent and build order. Stale claims removed: `CLAUDE.md` still called the backend and AI service "not started", the plan still marked the phases as in progress. The data model gained the columns added since it was written (`prompt_key`, the spelling hint ladder, `meaning_ar_normalized`, the second lexicon provenance), and the security document gained the four hostile-input properties the adversarial pass produced. |
| 2026-08-19 | Adversarial pass (ADR-036). The reported dashboard crash turned out to be two faults meeting: the custom-range dialog disposed its text controller while the dialog was still animating away — the next frame read a dead controller and closed the app — and a large enough number overflowed `AddDays` on the server, answering 500 and emptying the dashboard. Both fixed, plus two more found by sweeping every endpoint with hostile values: an unreadable query value was a 500 rather than a 400, and a pasted control character crashed any search because PostgreSQL refuses a NUL byte in text. Two mock/real divergences closed as well (the mock forked a second session instead of resuming, and accepted a search term the server caps). Three new suites whose assertion is that nothing was thrown; the hostile sweep now ends with zero unhandled exceptions in the server log. 260 Flutter tests, 303 backend tests. |
| 2026-08-18 | Language sweep (ADR-035). The line now falls at what the text *is*, not where it came from: the app talking to the learner follows the app language — instructions, evaluation feedback, every error message — while the material being learned stays English, passages, comprehension questions, options, the spoken conversation and the whole placement bank, whose difficulties are calibrated on the English wording. Three mechanisms: fixed instructions travel as a key rather than a sentence (`promptKey`), so the client says them in the learner's language while generated questions carry no key and are shown exactly as they arrived; the client sends `Accept-Language` and the API asks the AI for its feedback in that language (verified against real Gemini — the Arabic feedback quotes the English words in English rather than transliterating them); and failures are localised by their stable error code, falling back to the server's sentence for anything newer than the app. 193 Flutter tests, 293 backend tests. |
| 2026-08-18 | Settings and dictionary round. Signing out now always lands on the login form: the product tour is marked seen when a session ends, because a device that has held an account is not a first-time visitor and a learner signing out is usually trying to come back as somebody else. The dictionary was opened up on three fronts (ADR-033, ADR-034): the 167 closed-class words WordNet does not carry — pronouns, auxiliaries, articles, prepositions, conjunctions, question words — are authored and imported with them, ranked ahead of homographs so `are` is the verb and not a unit of area; irregular forms resolve (`went` → `go`, `children` → `child`); one-letter words are matched exactly; and a query typed in Arabic now searches the meanings and returns the English words, folding diacritics off both sides against a stored, trigram-indexed column. Verified on the simulator against the real stack. 188 Flutter tests, 278 backend tests. |
| 2026-08-18 | Spelling section review. The single clue plus a masked-letters hint became one ladder of five rungs — dictionary definition → simplified definition → synonym → translation → number of letters — entered at the rung that suits the learner (C1 at the top, B2 one down, B1 at the synonym, A1/A2 at the translation) and stepped down one press at a time (ADR-032). Built server-side, because it depends on the level and on what the lexicon holds; empty rungs are skipped and a duplicate simplified definition is dropped, so every press changes something. The masked-letters hint is gone: it spelled out part of the word the task was asking for. `hint` left the wire for `hints`, the `Hint` column was dropped, and `SpellingClueKind` is now ordered hardest-first so the enum *is* the ladder. Verified on the simulator against the real stack: a B1 learner walks synonym → Arabic meaning → letter count in two presses. 186 Flutter tests, 267 backend tests. |
| 2026-08-18 | Speaking section review. The passive briefing (Part 2 §26) became an active warm-up: each word of the session with four meanings, shuffled server-side, marked server-side, and recorded nowhere — a miss returns to the back of the queue and the loop ends only when every word has been recalled once. It measures nothing: no word passes or fails on it and no level moves, pinned by a test that snapshots the word, its events and the level across a miss. No words means no warm-up, straight into the conversation. Speaking's level became changeable *during* the conversation — there is no passage to replace, so the new level is simply what the next turn is generated at — and, like Reading's, it writes through to Settings but never to the validated level. The header was already shared with Reading and Listening. 181 Flutter tests, 263 backend tests. |
| 2026-08-18 | Listening section review. Four of the seven points were already true because Reading and Listening share one screen — the enlarged header, the level control, the write-through to Settings and the LTR passage all applied to Listening the moment they applied to Reading; pinned with tests rather than assumed. Three were real: audio now stops at every section change (leaving the passage, moving between questions, completing, re-levelling) — for Listening a script still playing over the questions was handing out answers; the recording is handed back in the result area as a play/stop/slow control, ordered answers → audio → transcript, and deliberately never autoplaying while the learner reads their score; and the fallback transcript shown when a device cannot speak was the last English string still inheriting the Arabic interface's direction. 181 Flutter tests. |
| 2026-08-18 | Reading section review. Header and level badge enlarged; English content pinned LTR so it stops inheriting the Arabic interface's direction (measured before the fix: `TextDirection.rtl`, right-aligned) — fixed centrally via `EnglishText`, since the same defect ran through the dictionary, review and word detail. The generator now glosses its own passage (ADR-029): 81 words in a typical text, each with the meaning it carries *in that sentence* and its part of speech, so a tap is instant and unambiguous. A passage can be re-told at another level before the questions begin (ADR-030) — same story, new language, questions regenerated, choice written through to Settings but never to the validated level. Comprehension questions are asked once; only words come back (ADR-031). Verified end to end against real Gemini. 175 Flutter tests, 259 backend tests. |
| 2026-08-18 | Device-testing round. Four reported bugs fixed: placement never sent the `SPOKEN` wire type so Speaking was answered in a text box (ADR-022's sibling — the client had the microphone all along); the "Sign in" link on register used `pop()` and did nothing when arrived at from the tour; sign out was buried below four sections of Settings; and voice selection ranked *unknown* voices above the platform default, so iOS novelty voices (Zarvox, Trinoids) could become the tutor. Two crashes found while fixing them: `ref.read` in `SpokenAnswerField.dispose` threw during tree finalisation and killed any navigation happening at that moment — which is what actually made sign-out do nothing — and sign-out awaited the server before clearing the session, so a slow network froze the button. Then three product changes: the AI now places Speaking and Writing (ADR-026), the ladder opens easy and never runs uphill (ADR-027), and the microphone became push-to-talk (ADR-028). Placement results reworded as estimates, said before the bands are shown. 169 Flutter tests, 252 backend tests. |
| 2026-08-17 | Part 3 of the specification. Append-only activity log (ADR-025) written at registration, sign-in, word added, session start/complete, review and placement completion — `activeToday`, the daily series and the sign-in count now come from it rather than from `LastLoginAt`, which could only ever record one moment. Admin learner list gained search, pagination and a Today/5/10/custom window; the overview honours the same window, scoping words and sessions but deliberately *not* pipeline completion. New Owner views: a learner's vocabulary filtered by pipeline state, one word's whole journey from the event log, and the placement evidence behind a level with initial-vs-current bands. Final QA sweep as a test: every learner screen in both languages, both themes and two device sizes, asserting on layout exceptions rather than eyeballing. 149 → 158 Flutter tests, 233 → 245 backend tests, 8 integration journeys green. |
| 2026-08-17 | Part 2 of the three-part specification. Weekly review auto-advances on selection (§9–§12). Reading rebuilt: every word tappable, server-resolved definitions with add-to-pipeline (`/api/words/define`, ADR-022), target words underlined at full strength and never defined mid-session, passage typography. **Bug found:** the real backend never sent `content.targetSpans`, so no target word had ever been underlined outside the mock. Listening: the clip plays on its own and the same control stops it, state read from `SpeechService`; passage length now scales with level and is shorter for listening. Speaking opens on a briefing of its words (§26). Spelling: letter pool padded with decoys, three-tier clue by level with synonyms from shared glosses (ADR-024), per-letter undo. Vocabulary became **My Words** — one searchable list, no pipeline-state tabs, server-side search and real pagination (§42–§46, Part 3 §37). Practice sessions for an empty pipeline (§5, ADR-023). 135 → 149 Flutter tests, 204 → 233 backend tests, 7 integration journeys green on the simulator. **Second bug found:** `/api/words` returned 400 without explicit `page`/`pageSize` once paging was added — non-nullable minimal-API query parameters are required, not defaulted. |
| 2026-08-12 | Note: the in-app iOS Simulator control tool refuses to attach on this machine (it reports Xcode as "not selected" even though `xcode-select -p` is correct), so on-device verification used `flutter run` + `xcrun simctl io … screenshot`, and flow verification used driver-level widget tests instead of tapping through the simulator. |
| 2026-08-15 | Sessions and weekly review on the real backend. `SkillSession`/`SessionItem` with the requeue loop, `SessionEndpoints` (start/answer/writing/speaking/complete/abandon/resume), `WeeklyReview` as measurement-only, two EF migrations applied to PostgreSQL. ADR-015 (the AI observes, the backend decides), ADR-016 (speaking passes on substantial use), ADR-017 (spelling borrows the Reading level). 144 → 161 backend tests. Three bugs found: EF discovered `Queue`/`CurrentItem` as navigations and added a shadow FK; the resilience decorator depended on the concrete HTTP class so its fallback could not be tested; context JSON was serialized PascalCase into an otherwise camelCase response. |
| 2026-08-15 | Closed the last two lifecycle gaps: the system-validated level engine (promote/demote/hold over an evidence window) and archiving on proven level growth, both per ADR-013. Level history — manual vs system-validated — now shows in the Owner drill-down. 99 → 118 tests. |
| 2026-08-15 | Demo review round 1, part 2. Rebuilt the five skill sessions: Reading with exactly five comprehension items then context-inference questions, Listening audio-only, Speaking as a reactive conversation, Writing as "use this word", Spelling per `MVP Core.txt` §33–34 with synonym clues and hints. Added the in-session learning loop (requeue, retry cap, first-attempt-only pass). Vocabulary pipeline keyed on WordNet sense id with prefix autocomplete and server-side re-resolution. Security audit + `07-SECURITY.md`. Resilience pass. 61 → 99 tests. |
| 2026-08-15 | Demo review round 1, part 1. Arabic default (ADR-010), welcome screen, interests editor, adaptive placement (ADR-009 + `06-PLACEMENT-ALGORITHM.md`), Spelling de-levelled (ADR-008), Owner dashboard, vocabulary validation and duplicates (ADR-012). Backend confirmed as C# + PostgreSQL (ADR-011). |
| 2026-08-12 | Read all 7 requirement documents. Created `docs/` (plan, phases, ADRs, data model, API contract) and `CLAUDE.md`. Built Phases 1–4: full Flutter app with design system, bilingual RTL UI, contract layer, mock backend engine, all five skill sessions, weekly review, settings. Analyzer clean, 15 tests green, runs on iOS Simulator. |
