# WordOS — The learning funnel

> Where students stop on the way to Active Vocabulary, and where words do
> (ADR-144). Admin site → قمع التعلم. Computed in
> `backend/src/WordOs.Api/Admin/IntelFunnel.cs`, and nowhere else: the Overview,
> the investigator and WordOS AI read the same code.

## 1. The student funnel

Unique learners, counted by the day they **registered**.

| # | Stage | Reached when | Read from |
|---|---|---|---|
| 1 | Registration completed | the account exists | `users.CreatedAt` |
| 2 | First word added | a word is saved, even if deleted later | `words.AddedAt` |
| 3 | First practice started | a skill exercise is opened. Free practice does not count | `practice_started` |
| 4 | First skill completed | any word passes any skill | `word_events: SkillPassed` |
| 5 | Second skill completed | a **different** skill is passed. Reading again for another word is not a second skill | same |
| 6 | First word activated | a word enters Active Vocabulary | `word_events: EnteredActive` |

A later stage proves the earlier ones. A learner whose first exercise left no
record is not dropped from a stage they went past.

## 2. The word funnel

Words, counted by the day they were **added**, deleted ones included.

Added → meaning selected → first practice → first skill → second skill → all five
skills → Active.

Two of these steps can never lose a word, and the page says so:

- **Meaning selected always equals added.** WordOS does not save a word without a
  meaning.
- **Activated always equals all five passed.** Both happen in the same instant.

## 3. What each stage shows

| Figure | Meaning |
|---|---|
| Conversion | reached this stage ÷ reached the one before |
| Drop-off | 1 − conversion. Includes people who may still arrive |
| **Lost** | of those, the ones with no sign of coming |
| Average time | from the start, and from the previous stage |

**Drop-off and loss are different on purpose.** A student who registered this
morning has not been lost. "Where do we lose the most" uses loss.

Not lost: still active (seen within `InactiveDays`, 3), waiting out a spaced gap,
or arrived after the measurement window. The rest are lost, each with a reason:

| Students | Words |
|---|---|
| stopped before finishing setup | **the learner stopped** using the app |
| finished setup, never added a word | **the learner is active, the word keeps failing** its skill |
| added words, never opened an exercise | **the learner is active, its due exercise is not opened** |
| opened an exercise, answered nothing | deleted by the learner |
| answered, did not finish | |
| finished, nothing passed | |
| did not return after the first skill | |
| tried the second skill and failed | |
| stopped part-way to Active | |

The first three word reasons are the distinction the funnel was asked for: a
student who left, or a student who is here and whose words are stuck.

## 4. The measurement window

By default a stage counts whenever it was reached. An older learner has then had
longer to reach it. Choosing 7, 14 or 30 days counts only what happened in each
learner's or word's first N days, and leaves out those who have not had N days
yet (shown as excluded).

A word needs at least **8 days** to become Active: four gaps of
`SkillIntervalDays` (2). In a 7-day window the last stage is empty by design.

## 5. Filters

| Filter | Meaning |
|---|---|
| Date range | registration date for students, added date for words |
| Registration week | replaces the date range: those learners, and every word they have added |
| Platform, app version | the one the learner was **first** seen on |
| Level | Reading's level, measured where there is one |
| Activity | active or inactive, by `InactiveDays` |
| Skill | changes the stages to the path through that skill: arrived → opened → passed |

**Why the first version.** Learners who stay long enough to update would otherwise
gather in the newest one, and every release would look like an improvement.

Learners who have never sent a phone event are `unknown`, and every version up to
1.3.5 reported itself as `dev`. Version and platform become useful from the next
app release onwards.

## 6. Cohorts and learning retention

One row per registration week (Saturday to Friday) or day. A week is always shown
whole. "Open" marks a cohort that has not had time to reach the last stage.

**D1, D7, D30 learning retention**: of the cohort, the share with a learning
session — something answered — in the window that starts on that day.

- The window is three days: the day itself and `SkillIntervalDays` more. The app
  tells a learner with one word to come back in two days. Counting exactly day 1
  would report doing that as leaving.
- It is the same width for every cohort, and a learner is counted only once it has
  fully passed.

The Retention page's D1/D7/D30 are a different measure: opening the app on that
day **or any later one**.

## 7. Limits

- A learner who deletes their account disappears from every figure, including past
  cohorts (ADR-140).
- Times leave out learners whose schedule the Owner moved forward. They stay in
  the counts.
- Words refused before being saved, because the meaning was wrong, are not
  recorded. Any loss there is invisible to this funnel.
- `InactiveDays` is 3. A student who studies once a week is counted as lost between
  visits. It is configuration (`AdminIntel`).
