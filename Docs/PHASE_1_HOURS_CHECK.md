# Phase 1 hours check

Phase 1 makes timesheets, daily reports, Procore and analytics count hours the same way. Some hours that were already on screen will change. This page says which, why, and how to check them before the release.

## Status

| Check | Result |
|---|---|
| API tests | 475 of 475 pass |
| Web tests and production build | 255 of 255 pass; the build succeeds |
| Real SQL Server | Done on a temporary local database with invented data: migrations, timesheets, analytics, time off approval and a replacement accepted twice |
| Old hours next to new hours on QA (`dbshiftbase`) | **Not done.** It needs the QA database password |
| Walk through on QA with a phone and a kiosk | **Not done.** It needs this branch deployed to QA |

Don't deploy to production until the last two rows are done.

## 1. Compare the hours

Both scripts only read. Run them with SSMS or `sqlcmd`, with an account that has read access.

1. `Docs/sql/2026-12-worked-hours-check.sql`: set the company, time zone, days and break minutes at the top. It lists each person and day whose hours change, with a reason.
2. `Docs/sql/2026-12-timeoff-hours-check.sql`: lists approved time off whose stored hours were wrong. No balance is changed. Someone has to decide what to correct.

What each reason means:

| Reason | What happened before |
|---|---|
| Evening or night shift | Days were cut at midnight UTC, so a shift ending after 7 or 8 PM in New York was lost |
| Kiosk punches | The old timesheet did not count punches from the kiosk |
| Several shifts that day | Only one clock-in and one clock-out were counted |
| The real break is used | 30 minutes were always taken off |
| A punch is missing | The day was left out, or paired with the wrong punch |
| CHECK BY HAND | Nothing above explains it. Look at that person's punches before the release |

The first script also lists sites with no time zone, or with UTC, and shows the company zone. Fix those first: a UTC site gets UTC days.

## 2. Walk through on QA

Use tests 5.9 to 5.11, 8.9 to 8.13 and 9.7 in `E2E_TEST_PLAN.md`. Never use a live Procore project. Use a test project, or leave Procore disconnected.

Before approving anything on QA, look for daily reports that were submitted earlier and never approved. After this release, approving one sends it to Procore if the connection is on.

## Release note for admins

> **Hours are now the same everywhere in Loqzen.** Timesheets, daily reports, Procore and analytics use the same punches and the same rules. When you open past weeks you may see different hours:
>
> - Punches from the kiosk now count.
> - Evening and night shifts now appear, on the day they started.
> - If someone worked two shifts in a day, both count.
> - If someone punched their break, the real break is taken off. If not, your company's automatic break is used (30 minutes unless you change it in Company settings).
> - A day with a missing punch shows as unfinished and can't be approved until you fix it.
> - If Loqzen clocked someone out automatically, the day shows "Clocked out automatically". Check the time before approving it. **Select all** skips these days.
> - The hours on the phone's home screen are still a quick estimate, without breaks.
>
> **Approvals are safer.** If a punch changes after you approve a day, the day goes back to waiting. Changing the automatic break does the same for past days that used it. Days approved before this release say "Approved before hours were kept": check those before you pay them. Daily reports go to Procore only after someone approves them.
>
> **Time off counts 8 hours for each weekday.** Requests approved before this release keep the hours they had. We can give you a list of the ones to review.
>
> Hours already exported or sent to Procore were not changed.
