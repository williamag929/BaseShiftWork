# Phase 1: Trustworthy records — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Hours, approvals, Procore totals, time off and shift replacements are correct and carry a trustworthy approver, before any one-tap or assistant approval is built on them.

**Architecture:** One pure `WorkedTimeCalculator` turns punches into shifts; one `WorkedTimeService` loads data and attributes site and area. Timesheets, daily reports, Procore and analytics all read from that service. Approvals resolve the approver from the token, and multi-step approvals save everything or nothing.

**Tech Stack:** .NET 9, EF Core, SQL Server, xUnit + Moq + EF InMemory; Angular 19; React Native (Expo 54).

**Spec:** `Docs/superpowers/specs/2026-12-21-assistant-and-by-hand-mobile-design.md` (sections 5, 10 and 12)

## Global Constraints

- Branch `feature/trustworthy-records` from `origin/main`. Local `main` is behind: fetch first.
- Controllers stay thin; logic lives in services. Return DTOs, never EF models. Every query filters by `CompanyId`.
- Code names keep `ShiftWork`; text people see says Loqzen.
- New text people see exists in English and Spanish.
- `ShiftEvent.EventDate` is a real UTC instant. `Schedule` and `ScheduleShift` times are wall-clock digits labelled UTC. Never compare them without converting.
- Punch types are stored as `clockin` / `clockout`. Readers accept any case, with or without `_`.
- Automatic break stays 30 minutes when no break is recorded, as today, as a company setting.
- `dbshiftbase` is the QA database. Migrations here only add columns.
- No assistant, mobile redesign, roles redesign or foreman scoping in this phase.
- API tests: `dotnet test ShiftWork.Api.Tests`. All must pass before each commit.

## Review Focus

1. A night shift across a daylight saving change: worked hours follow real elapsed time (Task 3).
2. A person still at work when an admin opens timesheets: shown as open, never as an error or approvable (Tasks 3, 5).
3. A clock-in forgotten on Monday followed by a clock-out on Friday: not a 96-hour shift (Task 3).
4. Someone corrects a punch after the day was approved: the day goes back to waiting (Task 7).
5. Two managers accept a replacement at the same moment: one wins, the other gets a clear 409 (Task 11).

## File Structure

| File | Responsibility |
|---|---|
| `ShiftWork.Api/Services/PunchTypes.cs` (new) | Punch type constants and normalization |
| `ShiftWork.Api/Services/LineupTime.cs`, `CompanyTimeZoneService.cs` (new here) | Time zone helpers, copied unchanged from `origin/feature/mobile-lineup-app` so that branch merges cleanly |
| `ShiftWork.Api/Services/WorkedTimeCalculator.cs` (new) | Pure pairing and hours; no database |
| `ShiftWork.Api/Services/WorkedTimeService.cs` (new) | Loads punches, settings and schedules; attributes site and area |
| `ShiftWork.Api/Services/ActingPersonService.cs` (new) | Who is making this request |
| `ShiftWork.Api/Services/TimeOffDecisionService.cs` (new) | Time off hours and decision |
| `ShiftWork.Api/Services/ReplacementService.cs` (new) | Accepting a replacement |
| `ScheduleShiftSummaryService`, `DailyReportService`, `ProcoreService`, `AnalyticsService` | Read hours from `IWorkedTimeService`; their own pairing code is deleted |

---

### Task 1: One spelling for punch types (F1, F13)

Kiosk punches are saved as `ClockIn`, others as `clockin`, and Procore and daily reports look for `clock_in`.

**Files:** Create `ShiftWork.Api/Services/PunchTypes.cs`. Modify `KioskService.cs`, `ShiftEventService.cs`. Test `ShiftWork.Api.Tests/ShiftEvents/PunchTypesTests.cs`, `Kiosk/KioskServiceClockTests.cs`.

**Interfaces — Produces:**
```csharp
public static class PunchTypes
{
    public const string ClockIn = "clockin", ClockOut = "clockout", BreakStart = "break_start", BreakEnd = "break_end";
    public static string? Normalize(string? raw);              // unknown types come back unchanged
    public static readonly string[] StoredVariants;            // clockin, clock_in, ClockIn, clockout, clock_out, ClockOut, break_start, break_end
}
```

- [ ] **Step 1: Write the failing tests**
```csharp
[Theory]
[InlineData("ClockIn", "clockin")] [InlineData("clock_in", "clockin")] [InlineData("clockin", "clockin")]
[InlineData("CLOCK_OUT", "clockout")] [InlineData("break_start", "break_start")] [InlineData("sick", "sick")] [InlineData(null, null)]
public void Normalize_MapsKnownSpellings(string? raw, string? expected) => Assert.Equal(expected, PunchTypes.Normalize(raw));

// KioskServiceClockTests: ClockFromKiosk_StoresNormalizedType
// send EventType = "ClockIn"; the saved ShiftEvent.EventType is "clockin"; the response EventType stays "ClockIn"
```
- [ ] **Step 2: Run** `dotnet test ShiftWork.Api.Tests --filter "PunchTypes|KioskServiceClock"`. Expected: FAIL.
- [ ] **Step 3: Implement.** Normalize on write in `KioskService.ClockFromKiosk` and `ShiftEventService` create and update. The kiosk response keeps `ClockIn` / `ClockOut`, which the kiosk app expects, including when a retried punch returns the original result. Do not rewrite old rows.
- [ ] **Step 4: Run the same filter, then all API tests.** Expected: PASS.
- [ ] **Step 5: Commit** `fix(api): store one spelling of punch types`

### Task 2: Time zone helpers

**Files:** Create `LineupTime.cs` and `CompanyTimeZoneService.cs` with `git show origin/feature/mobile-lineup-app:<path>`, and `ShiftWork.Api.Tests/Lineup/LineupTimeTests.cs` the same way. Modify `Program.cs`.

**Interfaces — Produces:** `ICompanyTimeZoneService.GetAsync(string companyId) : Task<TimeZoneInfo>`; `LineupTime.TryResolve(string? id, out TimeZoneInfo tz)`; `LineupTime.DayWindowUtc(DateOnly date, TimeZoneInfo tz)`.

- [ ] **Step 1: Copy the three files without edits** and register `AddScoped<ICompanyTimeZoneService, CompanyTimeZoneService>()`.
- [ ] **Step 2: Run** `dotnet test ShiftWork.Api.Tests --filter LineupTime`. Expected: PASS. If a copied test needs a type that exists only on that branch, leave that one test out and name it in the commit message.
- [ ] **Step 3: Commit** `feat(api): bring time zone helpers from the lineup branch`

### Task 3: Worked time calculator (F3, F4, F5)

**Files:** Create `WorkedTimeCalculator.cs`. Test `ShiftWork.Api.Tests/WorkedTime/WorkedTimeCalculatorTests.cs`.

**Interfaces — Consumes:** `PunchTypes`. **Produces:**
```csharp
public enum WorkedShiftState { Complete, Open, MissingClockOut, MissingClockIn }
public record Punch(Guid Id, int PersonId, string Type, DateTime AtUtc, int? LocationId, bool AutoClockOut, bool Manual);
public record WorkedShift(int PersonId, DateOnly Day, DateTime? InUtc, DateTime? OutUtc, int? LocationId,
    int WorkedMinutes, int BreakMinutes, bool BreakAutoDeducted, bool AutoClockOut, bool Manual, WorkedShiftState State);
public static class WorkedTimeCalculator
{
    public static readonly TimeSpan MaxShift = TimeSpan.FromHours(24);
    public static IReadOnlyList<WorkedShift> Calculate(IEnumerable<Punch> punches, Func<int?, TimeZoneInfo> zoneForLocation,
        int autoDeductBreakMinutes, TimeSpan openLimit, DateTime nowUtc);
}
```

**Rules**
1. Per person, sort by time. At the same instant a clock-out comes before a clock-in.
2. A clock-in pairs with the next clock-out within `MaxShift`. A second clock-in, or a clock-out beyond `MaxShift`, closes the first one as unfinished.
3. Unfinished: `Open` if it is the person's last clock-in and `nowUtc - InUtc < openLimit`; otherwise `MissingClockOut`. Worked minutes are 0.
4. A clock-out with no clock-in is `MissingClockIn`, on the local day of the clock-out.
5. `Day` is the local date of the clock-in in the punch location's zone.
6. Break minutes are the sum of paired breaks inside the shift. An unpaired break start is ignored. With no paired break, use `autoDeductBreakMinutes` and set `BreakAutoDeducted`.
7. Worked minutes = elapsed real minutes, rounded to the nearest minute, minus break, never below 0.

- [ ] **Step 1: Write the failing tests.** New York zone, auto break 30, open limit 12 hours, unless noted. Times are local.

| Test | Input | Expected |
|---|---|---|
| `DayShift` | in 7:00, out 15:30 | 1 shift, 480 min, auto break |
| `EveningShift_StaysOnOneDay` | Jan 5 in 14:00, out 22:00 | 1 shift, day Jan 5, 450 min |
| `Overnight_BelongsToStartDay` | Jan 5 in 22:00, Jan 6 out 6:00 | day Jan 5, 450 min |
| `SplitShift` | 7:00–11:00, 13:00–17:00 | 2 shifts, 210 min each |
| `RecordedBreak_ReplacesAutoBreak` | 7:00–15:30, break 12:00–12:45 | 465 min, break 45, not auto |
| `UnpairedBreakStart_IsIgnored` | 7:00–15:30, break start 12:00 | 480 min, auto break |
| `SpringForward` | Mar 13 2027 in 22:00, Mar 14 out 6:00 | 390 min |
| `FallBack` | Nov 6 2027 in 22:00, Nov 7 out 6:00 | 510 min |
| `StillWorking_IsOpen` | in 7:00, now 10:00 | `Open`, 0 min |
| `ForgottenClockOut` | in 7:00 yesterday, now today 10:00 | `MissingClockOut` |
| `OutDaysLater_IsNotOneShift` | Mon in 7:00, Fri out 15:00 | Mon `MissingClockOut`, Fri `MissingClockIn` |
| `TwoClockIns` | in 7:00, in 7:05, out 15:30 | first `MissingClockOut`, second 475 min |
| `UnorderedInput` | out before in, in the list | same as `DayShift` |
| `MixedSpelling` | `ClockIn`, `clock_out` | same as `DayShift` |
| `ShorterThanBreak` | in 7:00, out 7:10 | 0 min |

- [ ] **Step 2: Run** `dotnet test ShiftWork.Api.Tests --filter WorkedTimeCalculator`. Expected: FAIL.
- [ ] **Step 3: Implement `Calculate`** following the seven rules. No database, no clock access.
- [ ] **Step 4: Run again.** Expected: PASS.
- [ ] **Step 5: Commit** `feat(api): calculate worked time in one place`

### Task 4: Worked time service (F2)

**Files:** Create `WorkedTimeService.cs`. Modify `Models/CompanySettings.cs`, `DTOs/CompanySettingsDto.cs`, `Program.cs`; migration `AddAutoDeductBreakMinutes`; the Angular company settings form and `messages.es.xlf`. Test `ShiftWork.Api.Tests/WorkedTime/WorkedTimeServiceTests.cs`.

**Interfaces — Consumes:** Tasks 1–3. **Produces:**
```csharp
public record AttributedShift(WorkedShift Shift, int? LocationId, int? AreaId);
public interface IWorkedTimeService
{
    Task<IReadOnlyList<AttributedShift>> GetAsync(string companyId, DateOnly from, DateOnly to, int? personId = null, int? locationId = null);
}
// CompanySettings.AutoDeductBreakMinutes : int = 30
```
Constructor: `(ShiftWorkContext, ICompanySettingsService, ICompanyTimeZoneService, TimeProvider)`.

**Rules**
- Load punches from the day before `from` to two days after `to`, calculate, then keep shifts whose `Day` is in range, so shifts on the edge are never cut.
- Zone: the location's `TimeZone` if valid, otherwise the company zone.
- Open limit: `AutoClockOutAfter` hours; if it is 0 or less, 12.
- Site: the punch's `LocationId`; else `locationId` in its `EventObject`; else the person's schedule that day whose start is nearest the clock-in. Look in `Schedules` first, then `ScheduleShifts`. Ignore status `void`. `Schedule.PersonId` is a string.
- Area: from that day's schedule at the same site; otherwise null.
- `AutoClockOut` and `Manual` come from the `autoClockOut`, `manualClockIn` and `manualClockOut` flags in `EventObject`. Malformed JSON means false.

- [ ] **Step 1: Write the failing tests:** `UsesPunchLocationBeforeSchedule`, `FindsSiteFromSchedule_WhenPunchHasNone` (a `Schedule` row and no `ScheduleShift`), `FindsSiteFromScheduleShift_WhenNoSchedule`, `IgnoresVoidSchedules`, `EveningShiftOnLastDay_IsIncluded`, `PreviousDayOvernight_IsExcluded`, `FiltersByLocationAfterAttribution`, `NeverReturnsAnotherCompany`, `UsesCompanyBreakSetting` (setting 0: 7:00–15:30 is 510 min), `MalformedEventObject_DoesNotFail`.
- [ ] **Step 2: Run** `dotnet test ShiftWork.Api.Tests --filter WorkedTimeService`. Expected: FAIL.
- [ ] **Step 3: Add the setting and the migration:** `dotnet ef migrations add AddAutoDeductBreakMinutes --project ShiftWork.Api`. The migration must only add the column, default 30.
- [ ] **Step 4: Implement the service** and register it as scoped.
- [ ] **Step 5: Add the setting to the web form** beside the break settings. Label: "Break taken off automatically (minutes)" / "Descanso descontado automáticamente (minutos)". Help: "Used when nobody records a break." / "Se usa cuando nadie registra un descanso." Allowed: 0 to 120.
- [ ] **Step 6: Run all API tests and the Angular build.** Expected: PASS.
- [ ] **Step 7: Commit** `feat: worked time service and automatic break setting`

### Task 5: Timesheets use the service

**Files:** Modify `ScheduleShiftSummaryService.cs`, `DTOs/ScheduleShiftSummaryDto.cs`, Angular `summary-shift.service.ts` and the `shiftsummaries` component. Test `ShiftWork.Api.Tests/WorkedTime/ScheduleShiftSummaryServiceTests.cs`.

**Interfaces — Consumes:** `IWorkedTimeService.GetAsync`. **Produces:** new DTO fields `Issue` (null, `open`, `missing-clock-out`, `missing-clock-in`, `auto-clock-out`), `BreakAutoDeducted`, `ShiftCount`. Existing fields keep names and types; `MinStartTime` and `MaxEndTime` become nullable.

- [ ] **Step 1: Write the failing tests:** `KioskPunches_Appear`; `EveningShift_Appears`; `SplitShift_IsOneRow` (two shifts, summed hours and breaks, first in, last out, `ShiftCount` 2); `MissingClockOut_IsShownWithIssue` (0 hours); `StillWorking_HasIssueOpen`; `LocationFilter_UsesAttributedSite`; `ApprovalStatus_IsJoinedByPersonAndDay`.
- [ ] **Step 2: Run** `dotnet test ShiftWork.Api.Tests --filter ScheduleShiftSummaryService`. Expected: FAIL.
- [ ] **Step 3: Implement.** One row per person, day and site. `startDate` and `endDate` are local dates, both included. Load names, areas and approvals in single queries, not inside the loop. If several issues apply, show the first in the order listed above. Delete the old pairing code.
- [ ] **Step 4: Web.** Show the issue as a warning chip: "Still working" / "Trabajando"; "No clock-out" / "Sin salida"; "No clock-in" / "Sin entrada"; "Clocked out automatically" / "Salida automática". Disable approve for `open`, `missing-clock-out` and `missing-clock-in`. Show "Not recorded" / "Sin registrar" for an empty time.
- [ ] **Step 5: Run API and Angular tests.** Expected: PASS.
- [ ] **Step 6: Commit** `fix: timesheets show every shift, including unfinished ones`

### Task 6: The approver comes from the token (F6)

**Files:** Create `ActingPersonService.cs`. Modify `TimeOffRequestsController.cs`, `ShiftSummaryApprovalsController.cs`, `DailyReportsController.cs`, `Models/TimeOffRequest.cs`, `Models/ShiftSummaryApproval.cs`; migration `AddApproverCompanyUser`; Angular `time-off-request.service.ts`, `summary-shift.service.ts`, `shiftsummaries.component.ts`. Test `ShiftWork.Api.Tests/Authorization/ActingPersonServiceTests.cs`.

**Interfaces — Produces:**
```csharp
public record ActingPerson(int? PersonId, string? CompanyUserId);
public interface IActingPersonService { Task<ActingPerson> ResolveAsync(ClaimsPrincipal user, string companyId); }
// new nullable string column on both models: ApprovedByCompanyUserId
```

**Rules:** `personId` claim, only if that person belongs to `companyId`; otherwise match `Person.Email` to the email claim inside the company, ignoring case. `CompanyUserId` from `Uid`, then email. If both are null, the action returns 403.

- [ ] **Step 1: Write the failing tests:** `UsesPersonIdClaim`, `IgnoresPersonIdFromAnotherCompany`, `MatchesWebUserByEmail`, `WebAdminWithoutPerson_ReturnsCompanyUserOnly`, `UnknownUser_ReturnsBothNull`; and for the two controllers, `ClientSuppliedApprover_IsIgnored` (send 999, the stored approver is the token's person).
- [ ] **Step 2: Run** `dotnet test ShiftWork.Api.Tests --filter "ActingPerson|ClientSuppliedApprover"`. Expected: FAIL.
- [ ] **Step 3: Implement.** Keep accepting `approverId` and `ApprovedBy` in requests, but ignore them, so older clients keep working. `DailyReportsController.GetPersonId()` uses the same service.
- [ ] **Step 4: Stop sending both fields from Angular.**
- [ ] **Step 5: Run all API and Angular tests.** Expected: PASS.
- [ ] **Step 6: Commit** `fix(security): take the approver from the signed-in user`

### Task 7: An approval covers the hours that were approved

**Files:** Modify `Models/ShiftSummaryApproval.cs`, `ScheduleShiftSummaryService.cs`, `ShiftSummaryApprovalsController.cs`; create `Services/ShiftSummaryApprovalService.cs`; migration `AddApprovedMinutes`; Angular `shiftsummaries`. Test `ShiftWork.Api.Tests/WorkedTime/ShiftSummaryApprovalServiceTests.cs`.

**Interfaces — Consumes:** `IWorkedTimeService`, `ActingPerson`. **Produces:**
```csharp
public interface IShiftSummaryApprovalService
{ Task<ApprovalResult> SetAsync(string companyId, UpdateShiftSummaryApprovalRequest request, ActingPerson actor); }
public record ApprovalResult(bool Ok, string? Error);
// ShiftSummaryApproval.ApprovedMinutes : int?     ScheduleShiftSummaryDto.ChangedAfterApproval : bool
```
Approval stays per person and day. `ApprovedMinutes` is the day's total across sites.

- [ ] **Step 1: Write the failing tests:** `Approve_StoresMinutes`; `Approve_OpenOrUnfinishedDay_IsRefused` (409, "Finish the clock-in and clock-out first."); `PunchEditedAfterApproval_ShowsShiftedAndChanged`; `ApprovalFromBeforeThisChange_StaysApproved` (null minutes); `UnknownStatus_IsRefused` (400; allowed: not_shifted, shifted, approved, avoid); `PersonFromAnotherCompany_IsRefused` (404).
- [ ] **Step 2: Run** `dotnet test ShiftWork.Api.Tests --filter ShiftSummaryApprovalService`. Expected: FAIL.
- [ ] **Step 3: Implement.** When approved minutes differ from calculated minutes, the summary returns `Status = "shifted"` and `ChangedAfterApproval = true`. The approval row is not rewritten, so the record of what was approved survives.
- [ ] **Step 4: Web.** Chip "Changed after approval" / "Cambió después de aprobar". Send `day` as `shift.day.substring(0, 10)`, not through `toISOString()`, which can move the date.
- [ ] **Step 5: Run all API and Angular tests.** Expected: PASS.
- [ ] **Step 6: Commit** `feat: timesheet approval covers the approved hours`

### Task 8: Daily reports and Procore use the same hours (F1, F2)

**Files:** Modify `DailyReportService.cs`, `ProcoreService.cs`. Test `DailyReports/DailyReportServiceTests.cs`, new `ShiftWork.Api.Tests/Procore/ProcoreHoursTests.cs`.

**Interfaces — Consumes:** `IWorkedTimeService.GetAsync(companyId, date, date, locationId: id)`. Both constructors gain an `IWorkedTimeService` parameter.

- [ ] **Step 1: Write the failing tests:** `Report_CountsKioskAndPhonePunches` (two people, 8.0 hours each: 2 employees, 16.0 hours); `Report_IncludesUnscheduledPersonAtSite`; `Report_ExcludesUnfinishedShifts`; `Report_EveningShift_CountsOnItsOwnDay`; `Procore_ManpowerPayload_HasHoursPerCostCode`; `Procore_TimecardPayload_HasHoursPerMappedPerson`. For Procore, capture the request with a fake `HttpMessageHandler`, as `FakePush` does.
- [ ] **Step 2: Run** `dotnet test ShiftWork.Api.Tests --filter "DailyReport|ProcoreHours"`. Expected: FAIL.
- [ ] **Step 3: Implement.** Replace `AggregateShiftTotalsAsync` and `GetPerPersonHoursAsync`. For cost codes, group each shift by its area's `CostCodeId`; a shift with no area goes to the null group. A person who worked two cost codes now counts in both, instead of falling into the null group. Hours are minutes / 60, rounded to 2 decimals.
- [ ] **Step 4: Change** "Pushed from ShiftWork" to "Pushed from Loqzen" in the Procore payload.
- [ ] **Step 5: Run all API tests.** Expected: PASS.
- [ ] **Step 6: Commit** `fix: daily reports and Procore count real punches`

### Task 9: Procore receives only approved reports (F12)

**Files:** Modify `DailyReportService.cs`, `DailyReportsController.cs`, `ProcoreService.cs`, `Program.cs`; Angular `daily-report.service.ts`, `daily-reports.component.ts`, `procore.component.html`; Mobile `services/daily-report.service.ts`, `app/(tabs)/daily-report.tsx`, and both translation files. Test `DailyReports/DailyReportServiceTests.cs`, Mobile `services/__tests__/daily-report.service.test.ts`.

**Interfaces — Produces:** `POST api/companies/{companyId}/locations/{locationId}/daily-reports/{reportId}/approve`, policy `reports.approve`; `IDailyReportService.ApproveAsync(Guid reportId, string companyId, ActingPerson actor) : Task<ReportDecision>` with `record ReportDecision(LocationDailyReport? Report, string? Error)`.

- [ ] **Step 1: Write the failing tests:** `Submit_DoesNotPushToProcore`; `Approve_PushesOnce`; `Approve_Draft_IsRefused` (409, "Submit the report first."); `Approve_Twice_DoesNotPushAgain` (409); `Update_WithStatusApproved_IsRefused` (400, "Use approve."); `Update_ApprovedReport_IsRefused` (409); `Approve_ProcoreFails_ReportStaysApproved`; `ManualSync_UnapprovedReport_IsSkipped` ("Approve the report first.").
- [ ] **Step 2: Run** `dotnet test ShiftWork.Api.Tests --filter DailyReport`. Expected: FAIL.
- [ ] **Step 3: Implement.** Allowed changes: Draft → Submitted through `PUT`, Submitted → Approved through `approve`. Totals are taken again at approval. `AutoPushOnSubmit` keeps its database name and now means "send when approved". Register the `reports.approve` policy; the permission is already seeded.
- [ ] **Step 4: Clients** call the new endpoint. Web setting label: "Send to Procore when a report is approved" / "Enviar a Procore cuando se aprueba un reporte". The phone shows Approve only for submitted reports; on 403 it shows "You can't approve reports." / "No puedes aprobar reportes."
- [ ] **Step 5: Run API, Angular and Mobile tests.** Expected: PASS.
- [ ] **Step 6: Commit** `fix: send reports to Procore only after approval`

### Task 10: Time off hours and decision (F11, F14)

Today one full day counts as 0 hours, and three days as 48. The phone shows 8 hours per weekday, so the server will match it.

**Files:** Create `TimeOffDecisionService.cs`. Modify `TimeOffRequestsController.cs`, `Program.cs`. Test `ShiftWork.Api.Tests/TimeOff/TimeOffDecisionServiceTests.cs`.

**Interfaces — Consumes:** `ActingPerson`, `IPtoService.ApplyTimeOff`. **Produces:**
```csharp
public interface ITimeOffDecisionService
{
    decimal CalculateHours(DateTime start, DateTime end, bool partial, TimeSpan? partialStart, TimeSpan? partialEnd);
    Task<TimeOffDecision> DecideAsync(string companyId, int requestId, bool approve, string? notes, ActingPerson actor);
}
public record TimeOffDecision(TimeOffRequest? Request, int StatusCode, string? Error);
```

- [ ] **Step 1: Write the failing tests.** Hours: one weekday = 8; Mon–Wed = 24; Fri–Mon = 16; Sat–Sun = 0; partial 9:00–12:00 = 3; end before start throws `ArgumentException`. Decision: `Approve_DeductsPto_AndRecordsApprover`; `Approve_WhenPtoFails_StaysPending` (the mock throws; read again from a new context: Pending, no `ShiftEvent`, 500); `Decide_AlreadyDecided_Returns409`; `Deny_DoesNotTouchPto`; `Approve_OldPendingRequest_RecalculatesHours`.
- [ ] **Step 2: Run** `dotnet test ShiftWork.Api.Tests --filter TimeOffDecision`. Expected: FAIL.
- [ ] **Step 3: Implement.** Inside one database transaction, call `ApplyTimeOff` before changing the request, because it saves by itself; then set the decision, balances and `ShiftEvent` in one `SaveChangesAsync`. Notify after commit. Do not change requests that are already approved.
- [ ] **Step 4: Add a read-only report** `Docs/sql/2026-12-timeoff-hours-check.sql` listing approved requests whose stored hours differ from the new rule, so William can decide what to do with past PTO balances. It must not update anything.
- [ ] **Step 5: Run all API tests.** Expected: PASS.
- [ ] **Step 6: Commit** `fix: time off uses real hours and saves all or nothing`

### Task 11: Accepting a replacement moves the shift (F7, F8)

`ReplacementRequest.ShiftId` holds a `Schedule` id: the web sends `match.scheduleId`.

**Files:** Create `ReplacementService.cs`. Modify `ReplacementRequestsController.cs`, `Models/ReplacementRequest.cs`, `Program.cs`. Test `ShiftWork.Api.Tests/Replacements/ReplacementServiceTests.cs`.

**Interfaces — Consumes:** `IScheduleValidationService.ValidateSchedule`, `PushNotificationService`. **Produces:** `IReplacementService.AcceptAsync(string companyId, int requestId, int personId, bool acceptWarnings, ActingPerson actor) : Task<ReplacementResult>` with `record ReplacementResult(ReplacementRequest? Request, int StatusCode, IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings)`. `AcceptReplacementDto` gains `bool AcceptWarnings = false`.

- [ ] **Step 1: Write the failing tests:** `Accept_MovesScheduleToNewPerson`; `Accept_RuleError_ChangesNothing` (overlap, 409); `Accept_Warning_NeedsConfirmation` (409 with warnings, then 200 with `acceptWarnings`); `Accept_PersonOnApprovedTimeOff_IsRefused`; `Accept_InactiveOrOtherCompanyPerson_IsRefused`; `Accept_VoidOrPastShift_IsRefused`; `Accept_SecondCaller_Gets409`; `Get_Works_WhenManagerApprovalIsRequired`.
- [ ] **Step 2: Run** `dotnet test ShiftWork.Api.Tests --filter Replacement`. Expected: FAIL.
- [ ] **Step 3: Implement.** Mark `ReplacementRequest.Status` with `[ConcurrencyCheck]` (no migration) and turn `DbUpdateConcurrencyException` into 409 "This shift was already covered." Save the schedule and the request together. Clear cache keys `schedules_{companyId}` and `schedule_{companyId}_{id}`. After saving, tell the new and the previous person. Remove the 403 from `GET`.
- [ ] **Step 4: Run all API tests.** Expected: PASS. In-memory tests null the daily and weekly limits, because `DateDiffMinute` does not run there.
- [ ] **Step 5: Commit** `fix: accepting a replacement moves the shift`

### Task 12: Analytics uses the same hours

**Files:** Modify `AnalyticsService.cs`. Test `Analytics/AnalyticsServiceTests.cs`.

**Interfaces — Consumes:** `IWorkedTimeService`. Constructor becomes `(ShiftWorkContext, IMemoryCache, IWorkedTimeService)`.

- [ ] **Step 1: Add the failing tests:** `Hours_MatchTimesheets_ForTheSameData` (kiosk punch, evening shift and split shift; totals equal the summary service); `LateArrival_ComparesLocalTimes` (New York, scheduled 7:00, clocked in 7:02 local: on time).
- [ ] **Step 2: Run** `dotnet test ShiftWork.Api.Tests --filter Analytics`. Expected: the new tests FAIL.
- [ ] **Step 3: Implement.** Build worked facts from the service. `ClockIn` in the fact is local wall time, to compare with scheduled times. `unclosedShifts` counts `MissingClockOut` and `Open`. Delete `DefaultBreakHours`. Existing expected values (7.5 from an 8-hour span) must not change.
- [ ] **Step 4: Run all API tests.** Expected: PASS.
- [ ] **Step 5: Commit** `fix: analytics and timesheets show the same hours`

### Task 13: Check against real data

**Files:** Create `Docs/PHASE_1_HOURS_CHECK.md`; update `Docs/E2E_TEST_PLAN.md`.

- [ ] **Step 1: Compare on QA.** For the last 14 days, list old and new hours per person and day, and explain every difference with a rule from Task 3. Read only.
- [ ] **Step 2: Walk through on QA:** kiosk punch, phone punch, evening shift, forgotten clock-out, corrected punch after approval, time off, replacement. Use a Procore test project, or leave Procore disabled and check the logged payload. Do not send to a live Procore project.
- [ ] **Step 3: Write the results** in `Docs/PHASE_1_HOURS_CHECK.md`, with a release note telling admins that some past hours will look different and why.
- [ ] **Step 4: Commit** `docs: phase 1 hours check`
- [ ] **Step 5: Open a pull request.** Do not merge or deploy without William's approval.

## Not in this plan

Roles and foreman scoping (phase 2), F9 (phase 2), F10 (phase 6, or sooner if the MCP server is public), any mobile redesign, correcting past PTO balances, and resending past reports to Procore.
