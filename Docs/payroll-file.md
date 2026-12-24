# The payroll file

"Export for payroll" on the hours page gives the hours of a period for the system that pays them (ADP, BambooHR or another). Loqzen counts hours. The file has no pay rates and no money.

## What goes in

- Days that are **approved** and whose approval still matches the punches.
- Approved time off of type **Vacation** or **PTO**, the two that are taken from the paid time off balance. Only the days inside the period.
- People who deleted their account, with their name and employee number.

What stays out is listed on screen before the download: days waiting for approval, changed after approval, still open or with a missing punch; days marked "avoid" (counted apart); Sick and Personal time off (the data does not say whether it is paid) and Unpaid time off; sample people. These are warnings and never stop the download.

## The automatic break

A company setting, the automatic break, is in minutes (30 by default, 0 turns it off). It is taken off **every** finished shift that has neither a recorded break (a break start and its end) nor a break typed by whoever corrected the shift:

- however short the shift is: a shift no longer than the break counts as 0 hours;
- once per shift, not once per day: two shifts in a day lose it twice.

The screen says, before the download, how many shifts in the file lost it and how many hours that was. An approved day that comes to 0 hours is not in the file and is listed with the reason.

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
| Time Off Type | `Vacation` or `PTO`. |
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
