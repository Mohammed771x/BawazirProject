# Tracking validation report — before and after ADR-143

> 2026-12-19. Measured on an Android 17 (API 37) emulator and on a copy of the
> local `wordos_dev` database. **The production database was not read**, so the
> 10,224 figure itself is not broken down here. §4 says how to do that.

## 1. What made the opens wrong

The app recorded `app_opened` on every `resumed`. Flutter sends `resumed`
whenever the app regains **focus**, which it loses without the learner leaving:
the notification shade, the app switcher, a permission or microphone dialog.

One of those cases fed itself. Every `resumed` also asked for the notification
permission. On Android, where it has been refused, asking opens a system screen.
That screen closing is a `resumed`, which recorded an open and asked again.

Same phone, same steps:

| What was done | Opens before | Opens now | Permission screens before | Now |
|---|---|---|---|---|
| Notification shade pulled 10 times, app never left | **10** | **0** | | |
| Permission screen dismissed 25 times (before) / once, then left alone 25 s (now) | **26** | **1** | **26** | **1** |
| App left and reopened 3 times | not measured | 3 | | 0 |
| Cold start, 4 times | not measured | 4 | | |

**What was not reproduced.** On Android 17 a permanently refused permission is
answered without opening a screen, so there the loop needs the learner to dismiss
each one. Earlier Android versions are expected to open and close that screen by
themselves, which would make the loop run with nobody touching the phone. That is
read from the code path, not seen: no Android 13–15 image was available.

## 2. Other defects found

| Defect | Effect |
|---|---|
| Cold starts were never reported: the app checked for a signed-in learner before the session was restored | opens **missing** |
| Each open made a new session id | app sessions as inflated as opens |
| Each repeated open reset the App Time clock | App Time too low |
| The lesson clock ran while the app was in the background | learning time too high |
| The Overview counted exercises **opened**; the metric dictionary also counted abandoned ones | two answers to "how many sessions" |
| Abandoning deletes the exercise, and the Overview read only that table | sessions **missing** |
| Learning time included free practice on one chart and not on the next | figures that disagree |
| A batch that failed to send was dropped | events lost |
| Two copies of one answer could both be recorded | an attempt counted twice |
| Events waiting at sign-out were sent under the next account | wrong learner |
| "Back to the start" and then play counted two replays | replays too high |
| Every release reported its version as `dev` | old and new builds indistinguishable |

## 3. The same data, counted both ways

A copy of `wordos_dev`, last 90 days, including the 36 false opens from §1.

| Figure | Before | After |
|---|---|---|
| App opens | 55 | 19 |
| App sessions | 56 | 14 |
| App Time (min) | 2.8 | 31.3 |
| Learning sessions | 28 | 26 |
| Learning time (min) | 32.2 | 12.5 |

Most of the drop in learning time is one Reading exercise: 18 minutes on screen
and no question answered. It is listed as opened but not answered.

Of 21 checks, 19 found nothing. The other two are the 36 repeated opens, which no
figure counts, and 3 exercises opened and never answered, which is not an error.
The log matches the source tables: 466 words added, 56 skills passed, 30 failed,
1 activated.

## 4. The production numbers

After the deploy, Settings → التحقق من الأحداث shows both countings for any
period, with the repeated opens by app version and by learner. To look before
then, run this read-only query on the production database:

```sql
SELECT u."DisplayName", e."Platform",
       count(*) FILTER (WHERE e."Name" = 'app_opened')       AS opens,
       count(*) FILTER (WHERE e."Name" = 'app_backgrounded') AS backgrounds
FROM analytics_events e JOIN users u ON u."Id" = e."UserId"
WHERE e."OccurredAt" > now() - interval '7 days'
GROUP BY 1, 2 ORDER BY opens DESC LIMIT 20;
```

A learner with thousands of opens and a handful of backgrounds is the loop.

**The fall from 75 sessions to 6 may be real.** The old count missed abandoned
exercises in both periods, so the corrected figures will differ. But nothing found
here makes completed exercises disappear, and repeated opens do not hide them.

## 5. What history cannot give back

- Cold starts that were never reported. For old periods, app sessions are a
  better guide than app opens.
- Individual attempts from before ADR-125. The sessions are restored, and the
  attempts are not invented.
- A lesson left without its screen being closed, on an old build.
