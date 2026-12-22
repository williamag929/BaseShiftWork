-- READ ONLY. Lists the hours timesheets showed before this release next to the hours they show now,
-- one row per person and local day, only where they differ. It changes nothing.
--
-- Before running, set the four values below. Use the Windows name of the company time zone:
-- 'Eastern Standard Time' is New York (it follows daylight saving).
--
-- Limits: it uses the company zone for every site (the app uses each site's own zone), and it
-- counts a break only when both of its punches exist. The app is the reference, not this script.
DECLARE @CompanyId nvarchar(50) = N'1';
DECLARE @Zone sysname = N'Eastern Standard Time';
DECLARE @Days int = 14;
DECLARE @AutoBreakMinutes int = 30;   -- Company settings > unpaid break taken automatically

DECLARE @To date = CAST(SYSUTCDATETIME() AT TIME ZONE 'UTC' AT TIME ZONE @Zone AS date);
DECLARE @From date = DATEADD(DAY, 1 - @Days, @To);

WITH punches AS (
    SELECT e.PersonId, e.EventDate AS AtUtc,
           -- The old screens only read these exact spellings; the kiosk stored ClockIn and ClockOut.
           CASE WHEN e.EventType COLLATE Latin1_General_BIN2 IN ('clockin', 'clockout') THEN 1 ELSE 0 END AS OldScreensSawIt,
           CASE REPLACE(LOWER(e.EventType), '_', '')
               WHEN 'clockin' THEN 'in' WHEN 'clockout' THEN 'out'
               WHEN 'breakstart' THEN 'bs' WHEN 'startbreak' THEN 'bs'
               WHEN 'breakend' THEN 'be' WHEN 'endbreak' THEN 'be' END AS Kind
    FROM dbo.ShiftEvents e
    WHERE e.CompanyId = @CompanyId
      AND e.EventDate >= DATEADD(DAY, -2, CAST(@From AS datetime2)) AND e.EventDate < DATEADD(DAY, 3, CAST(@To AS datetime2))
      AND REPLACE(LOWER(e.EventType), '_', '') IN ('clockin', 'clockout', 'breakstart', 'startbreak', 'breakend', 'endbreak')
),
inout AS (
    SELECT PersonId, AtUtc, Kind,
           LEAD(Kind)  OVER (PARTITION BY PersonId ORDER BY AtUtc, CASE Kind WHEN 'out' THEN 0 ELSE 1 END) AS NextKind,
           LEAD(AtUtc) OVER (PARTITION BY PersonId ORDER BY AtUtc, CASE Kind WHEN 'out' THEN 0 ELSE 1 END) AS NextAt,
           LAG(Kind)   OVER (PARTITION BY PersonId ORDER BY AtUtc, CASE Kind WHEN 'out' THEN 0 ELSE 1 END) AS PrevKind,
           LAG(AtUtc)  OVER (PARTITION BY PersonId ORDER BY AtUtc, CASE Kind WHEN 'out' THEN 0 ELSE 1 END) AS PrevAt
    FROM punches WHERE Kind IN ('in', 'out')
),
breaks AS (
    SELECT PersonId, AtUtc AS StartUtc, NextAt AS EndUtc
    FROM (SELECT PersonId, AtUtc, Kind,
                 LEAD(Kind)  OVER (PARTITION BY PersonId ORDER BY AtUtc) AS NextKind,
                 LEAD(AtUtc) OVER (PARTITION BY PersonId ORDER BY AtUtc) AS NextAt
          FROM punches WHERE Kind IN ('bs', 'be')) b
    WHERE Kind = 'bs' AND NextKind = 'be'
),
shifts AS (
    SELECT i.PersonId,
           CAST(i.AtUtc AT TIME ZONE 'UTC' AT TIME ZONE @Zone AS date) AS LocalDay,
           CASE WHEN i.Kind = 'in' AND i.NextKind = 'out' AND i.NextAt <= DATEADD(HOUR, 24, i.AtUtc)
                THEN DATEDIFF(SECOND, i.AtUtc, i.NextAt) / 60.0 END AS Elapsed,
           (SELECT SUM(DATEDIFF(SECOND, b.StartUtc, b.EndUtc) / 60.0) FROM breaks b
             WHERE b.PersonId = i.PersonId AND b.StartUtc >= i.AtUtc AND b.EndUtc <= i.NextAt) AS RecordedBreak
    FROM inout i
    WHERE i.Kind = 'in'
       OR i.PrevKind IS NULL OR i.PrevKind = 'out' OR i.PrevAt < DATEADD(HOUR, -24, i.AtUtc)   -- a clock-out with no clock-in
),
newhours AS (
    SELECT PersonId, LocalDay,
           ROUND(SUM(CASE WHEN Elapsed IS NULL THEN 0
                          WHEN Elapsed < COALESCE(RecordedBreak, @AutoBreakMinutes) THEN 0
                          ELSE Elapsed - COALESCE(RecordedBreak, @AutoBreakMinutes) END) / 60.0, 2) AS NewHours,
           COUNT(Elapsed) AS Shifts,
           SUM(CASE WHEN Elapsed IS NULL THEN 1 ELSE 0 END) AS UnfinishedPunches,
           MAX(CASE WHEN RecordedBreak IS NOT NULL THEN 1 ELSE 0 END) AS HasRecordedBreak
    FROM shifts GROUP BY PersonId, LocalDay
),
kioskdays AS (
    SELECT DISTINCT PersonId, CAST(AtUtc AT TIME ZONE 'UTC' AT TIME ZONE @Zone AS date) AS LocalDay
    FROM punches WHERE Kind IN ('in', 'out') AND OldScreensSawIt = 0
),
oldhours AS (   -- the old rule: one clock-in and one clock-out per UTC day, always minus 30 minutes
    SELECT PersonId, CAST(AtUtc AS date) AS LocalDay,
           ROUND(DATEDIFF(SECOND, MIN(CASE WHEN Kind = 'in' THEN AtUtc END), MIN(CASE WHEN Kind = 'out' THEN AtUtc END)) / 3600.0 - 0.5, 2) AS OldHours
    FROM punches WHERE Kind IN ('in', 'out') AND OldScreensSawIt = 1
    GROUP BY PersonId, CAST(AtUtc AS date)
    HAVING MIN(CASE WHEN Kind = 'in' THEN AtUtc END) IS NOT NULL AND MIN(CASE WHEN Kind = 'out' THEN AtUtc END) IS NOT NULL
)
SELECT p.Name, COALESCE(n.LocalDay, o.LocalDay) AS Day, o.OldHours, n.NewHours,
       CASE
           WHEN n.UnfinishedPunches > 0 THEN 'A punch is missing: shown as unfinished, no hours until fixed'
           WHEN k.PersonId IS NOT NULL THEN 'Kiosk punches: they were not counted before'
           WHEN n.Shifts > 1 THEN 'Several shifts that day: all are counted now'
           WHEN o.OldHours IS NULL OR n.NewHours IS NULL OR o.OldHours < 0 THEN 'Evening or night shift: now on the local day it started'
           WHEN n.HasRecordedBreak = 1 THEN 'The real break is used instead of 30 minutes'
           WHEN @AutoBreakMinutes <> 30 THEN 'The company break setting is used instead of 30 minutes'
           ELSE 'CHECK BY HAND'
       END AS Reason
FROM newhours n
FULL JOIN oldhours o ON o.PersonId = n.PersonId AND o.LocalDay = n.LocalDay
LEFT JOIN kioskdays k ON k.PersonId = n.PersonId AND k.LocalDay = n.LocalDay
LEFT JOIN dbo.People p ON p.PersonId = COALESCE(n.PersonId, o.PersonId)
WHERE COALESCE(n.LocalDay, o.LocalDay) BETWEEN @From AND @To
  AND (o.OldHours IS NULL OR n.NewHours IS NULL OR n.UnfinishedPunches > 0 OR ABS(o.OldHours - n.NewHours) >= 0.02)
ORDER BY p.Name, Day;

-- Sites whose time zone is UTC or empty: UTC sites get UTC days, so an evening shift lands on the next day.
SELECT l.LocationId, l.Name, l.TimeZone
FROM dbo.Locations l
WHERE l.CompanyId = @CompanyId AND (l.TimeZone IS NULL OR l.TimeZone IN ('', 'UTC', 'Etc/UTC', 'GMT'));

-- The company zone, for punches with no site and for time off. If CompanyZone is UTC and the company
-- isn't, an older save of Company settings replaced it: choose the zone there again and save.
SELECT c.CompanyId, c.Name, c.TimeZone AS CompanyZone, s.DefaultTimeZone AS SettingsZone
FROM dbo.Companies c
LEFT JOIN dbo.CompanySettings s ON s.CompanyId = c.CompanyId
WHERE c.CompanyId = @CompanyId;
