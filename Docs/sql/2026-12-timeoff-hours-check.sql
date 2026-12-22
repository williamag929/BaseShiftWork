-- READ ONLY. Lists approved time off whose stored hours differ from the new rule:
-- 8 hours per weekday, both dates included. It changes nothing.
--
-- Before this release the server stored the clock time between the two dates, so one full day
-- was 0 hours and three days were 48. Vacation and PTO rows here took the wrong number of hours
-- from a balance: HoursToGiveBack > 0 means too much was taken, < 0 means too little.
--
-- DatesHaveTime = 1: sent from the phone as a moment, not a date. The day can be one off for
-- requests made in the evening, so check those rows by hand.
WITH days AS (
    SELECT t.*,
           CAST(t.StartDate AS date) AS FirstDay,
           CAST(t.EndDate AS date)   AS LastDay
    FROM dbo.TimeOffRequests t
    WHERE t.Status = 'Approved'
),
hours AS (
    SELECT d.*,
           CASE
               WHEN d.IsPartialDay = 1 AND d.PartialStartTime IS NOT NULL AND d.PartialEndTime IS NOT NULL
                   THEN DATEDIFF(MINUTE, d.PartialStartTime, d.PartialEndTime) / 60.0
               ELSE 8.0 * (DATEDIFF(DAY, d.FirstDay, d.LastDay) + 1
                   - 2 * DATEDIFF(WEEK, d.FirstDay, d.LastDay)
                   - CASE WHEN (DATEPART(WEEKDAY, d.FirstDay) + @@DATEFIRST) % 7 = 1 THEN 1 ELSE 0 END   -- starts on Sunday
                   - CASE WHEN (DATEPART(WEEKDAY, d.LastDay) + @@DATEFIRST) % 7 = 0 THEN 1 ELSE 0 END)   -- ends on Saturday
           END AS NewHours
    FROM days d
)
SELECT h.CompanyId, h.PersonId, p.Name, h.TimeOffRequestId, h.Type, h.FirstDay, h.LastDay,
       h.HoursRequested AS StoredHours,
       h.NewHours,
       CASE WHEN h.Type IN ('PTO', 'Vacation') AND h.PtoBalanceAfter IS NOT NULL
            THEN h.HoursRequested - h.NewHours END AS HoursToGiveBack,
       CASE WHEN CAST(h.StartDate AS time) <> '00:00' OR CAST(h.EndDate AS time) <> '00:00' THEN 1 ELSE 0 END AS DatesHaveTime
FROM hours h
LEFT JOIN dbo.Persons p ON p.PersonId = h.PersonId
WHERE h.HoursRequested IS NULL OR ABS(h.HoursRequested - h.NewHours) >= 0.01
ORDER BY h.CompanyId, p.Name, h.FirstDay;
