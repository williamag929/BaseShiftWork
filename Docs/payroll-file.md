# The payroll file

"Export for payroll" on the hours page gives the hours of a period for the system that pays them (ADP, BambooHR or another). Loqzen counts hours. The file has no pay rates and no money.

## What goes in

- Days that are **approved** and whose approval still matches the punches.
- Approved time off of the types the company marks as **paid** (Company settings, Hours and overtime). Vacation and PTO are marked to begin with; Sick and Personal are not. Unpaid never goes in. Only the days inside the period.
- People who deleted their account, with their name and employee number.

What stays out is listed on screen before the download: days waiting for approval, changed after approval, still open or with a missing punch; days marked "avoid" (counted apart); time off of a type the company's settings do not mark as paid, and Unpaid time off; sample people. These are warnings and never stop the download.

Days somebody was **reported** sick or off (for example with "Report sick" on the schedule) with no approved request are listed too, as "reported sick, no approved request", whatever is marked as paid. A report carries no hours: make the request and approve it, and the days go in by the rules above.

## The automatic break

Company settings, Clock-In/Out, holds three values: the **minutes** (0 turns it off), **once a day** (yes or no) and a **limit of N hours** that the break never goes below (0 = no limit). A new company starts with 30 minutes, once a day, more than 6 hours. A company that never changed the rule keeps 30 minutes (or its own number) from every shift, however short.

The automatic break is only used when nobody recorded a break (a break start and its end) and whoever corrected the shift did not type one. A typed 0 counts as typed, and a typed break is kept when the times of that correction change, even if the number is the one that was already shown. Apps installed before this keep the older behaviour: a typed number is stored only when it differs from the one shown.

- **Once a day**: the elapsed time of all the person's finished shifts of the day, at every site, is added up. The minutes are taken once, from the longest shift (of two as long, the first), and no more than what the day has over N hours; if that shift is shorter than the deduction, only the shift is taken. A recorded or typed break on any shift of that day means no automatic break that day.
- **Each shift**: taken from every finished shift, no more than what that shift has over N hours.

With 30 minutes and 6 hours:

| Elapsed | Counted |
|---|---|
| 6:00 | 6:00 |
| 6:01 | 6:00 |
| 6:20 | 6:00 |
| 6:30 | 6:00 |
| 6:31 | 6:01 |
| 8:00 | 7:30 |

With N = 0 the whole break is taken, however short the shift. Recorded and typed breaks are never cut. A shift never goes below 0. The day of a shift is the local day, at its site, on which it started.

**A change never reaches days already worked.** Each change is kept with the first day it applies to: by default the first day of the next pay period. The earliest day that can be chosen is the start of the current pay period, the day after the last day anybody has worked or had approved, or the day after the first day of a rule already in force at any site, whichever is latest. Earlier days keep the rule they had, so their hours and approvals do not move. A change that has not started yet anywhere can be replaced or taken back; one already in force at any site is never replaced. Saving other settings leaves the rule as it is, and two saves at once take turns.

The screen says, before the download, how many shifts in the file lost an automatic break and how many hours that was. An approved day that comes to 0 hours is not in the file and is listed with the reason.

## Format

UTF-8 with BOM, comma separated, CRLF. Dates are `yyyy-MM-dd`; hours have two decimals and a dot. Column names and values such as `Vacation` are in English whatever the language of the screen.

| Column | Content |
|---|---|
| Employee Number | As typed on the person, leading zeros included. Empty when there is none. |
| Employee Name | |
| Period Start | First day asked for. |
| Period End | Last day asked for, included. |
| Date | Only in the "by day" shape. The day the shift started. |
| Site | Empty on time off. In totals, every site of the line, separated by `; `. |
| Cost Code | The cost code of the area **scheduled** for that person that day at that site. Empty when nothing with an area was scheduled, or the area has no code. |
| Cost Code Name | |
| Regular Hours | After breaks. |
| Overtime Hours | By the company's daily and weekly limits, following the order in which shifts were worked. |
| Time Off Hours | Paid time off, on its own lines. |
| Time Off Type | `Vacation`, `Sick`, `PTO` or `Personal`: the types marked as paid. |
| Approved By | Who approved the day or the time off. In totals, all of them, separated by `; `. |

"By day" has one line per person, day, site and cost code. "Totals" has one line per person and cost code (and one per time off type) for the period.

Hours are counted in minutes and rounded so that a person's lines add up to that person's rounded total, regular and overtime each. Both shapes add up to the same hours.

A name, a site, a cost code or a cost code name that starts with `=`, `+`, `-` or `@` gets a leading `'` so that a spreadsheet does not run it. An employee number is never changed.

A spreadsheet that opens a CSV directly may drop the leading zeros of employee numbers. Import the column as text, or load the file straight into the payroll system.

## Good to know

- One site, or a member limited to some sites: the file says on screen that it is partial. A file for one site has no time off.
- Each file is rounded on its own, so the files of each site added together can differ by hundredths from the file of all sites.
- The cost code is read when the file is made, not when the day is approved. Changing the schedule, or an area's cost code, after approving changes it, and the screen does not flag that.
- The download is the file that was shown. If anything changed in between, it is refused and the screen loads again.
- Other people's time off is included only for who may approve time off.
- Time off does not count toward overtime.
- Which time off types are paid applies to the file from the moment it is changed, also for past periods: a file downloaded again can differ. The screen says which types are paid. Balances and approvals are not touched.
- Work on a paid day off, approved or still waiting, is flagged on screen.
- A day left out still uses up the week. If it is fixed later, the overtime of later days in that week can move; the screen says so.
- Loqzen does not lock or remember what was exported. Export again after fixing a day and replace what was loaded before.

## Example (invented)

By day, one week. Ana works 45 hours and the week turns to overtime on Friday; Dana has no employee number and no planned area; Luis has a day of vacation.

```
Employee Number,Employee Name,Period Start,Period End,Date,Site,Cost Code,Cost Code Name,Regular Hours,Overtime Hours,Time Off Hours,Time Off Type,Approved By
00042,Ana Ejemplo,2027-01-04,2027-01-10,2027-01-04,North Yard,07-500,Roofing,9.00,0.00,0.00,,Marta Jefa
00042,Ana Ejemplo,2027-01-04,2027-01-10,2027-01-05,North Yard,07-500,Roofing,9.00,0.00,0.00,,Marta Jefa
00042,Ana Ejemplo,2027-01-04,2027-01-10,2027-01-06,North Yard,07-500,Roofing,9.00,0.00,0.00,,Marta Jefa
00042,Ana Ejemplo,2027-01-04,2027-01-10,2027-01-07,North Yard,07-500,Roofing,9.00,0.00,0.00,,Marta Jefa
00042,Ana Ejemplo,2027-01-04,2027-01-10,2027-01-08,North Yard,06-200,Finish carpentry,4.00,5.00,0.00,,Marta Jefa
,Dana Prueba,2027-01-04,2027-01-10,2027-01-06,North Yard,,,3.83,0.00,0.00,,Marta Jefa
00107,Luis Muestra,2027-01-04,2027-01-10,2027-01-04,Harbor Street,09-900,Painting,7.50,0.00,0.00,,Marta Jefa
00107,Luis Muestra,2027-01-04,2027-01-10,2027-01-05,,,,0.00,0.00,8.00,Vacation,Marta Jefa
```

Totals of the same week:

```
Employee Number,Employee Name,Period Start,Period End,Site,Cost Code,Cost Code Name,Regular Hours,Overtime Hours,Time Off Hours,Time Off Type,Approved By
00042,Ana Ejemplo,2027-01-04,2027-01-10,North Yard,06-200,Finish carpentry,4.00,5.00,0.00,,Marta Jefa
00042,Ana Ejemplo,2027-01-04,2027-01-10,North Yard,07-500,Roofing,36.00,0.00,0.00,,Marta Jefa
,Dana Prueba,2027-01-04,2027-01-10,North Yard,,,3.83,0.00,0.00,,Marta Jefa
00107,Luis Muestra,2027-01-04,2027-01-10,Harbor Street,09-900,Painting,7.50,0.00,0.00,,Marta Jefa
00107,Luis Muestra,2027-01-04,2027-01-10,,,,0.00,0.00,8.00,Vacation,Marta Jefa
```
