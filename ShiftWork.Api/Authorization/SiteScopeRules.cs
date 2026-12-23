using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;

namespace ShiftWork.Api.Authorization
{
    /// <summary>
    /// What a site-limited member gets from every company route that is open to them, keyed "Controller.Action".
    /// What is not here is closed to them.
    /// </summary>
    public static class SiteScopeRules
    {
        private static readonly Func<SiteCall, Task> Open = c => c.Run();

        public static readonly IReadOnlyDictionary<string, Func<SiteCall, Task>> All = new Dictionary<string, Func<SiteCall, Task>>
        {
            // Shifts
            ["Schedules.GetSchedules"] = c => c.KeepOrNotFound<ScheduleDto>(s => c.Scope.ReadsRecord(s.LocationId, s.PersonId)),
            ["Schedules.SearchSchedules"] = c => c.KeepOrNotFound<ScheduleDetailDto>(s => c.Scope.ReadsRecord(s.Location?.LocationId, s.PersonId)),
            ["Schedules.GetSchedulesPaged"] = SchedulesPaged,
            ["Schedules.GetSchedule"] = async c => await c.RunIf(await ReadsShift(c, c.Required<int>("scheduleId"))),
            ["Schedules.PostSchedule"] = c =>
            {
                var shift = c.Required<ScheduleDto>("scheduleDto");
                return c.RunIf(c.Scope.Changes(shift.LocationId, shift.PersonId));
            },
            ["Schedules.PutSchedule"] = async c =>
            {
                var shift = c.Required<ScheduleDto>("scheduleDto");
                await c.RunIf(c.Scope.Changes(shift.LocationId, shift.PersonId) && await ChangesShift(c, c.Required<int>("scheduleId")));
            },
            ["Schedules.DeleteSchedule"] = async c => await c.RunIf(await ChangesShift(c, c.Required<int>("scheduleId"))),
            ["Schedules.VoidSchedule"] = async c => await c.RunIf(await ChangesShift(c, c.Required<int>("scheduleId"))),

            // Parts of shifts
            ["ScheduleShifts.GetScheduleShifts"] = c => c.Keep<ScheduleShiftDto>(s => c.Scope.ReadsRecord(s.LocationId, s.PersonId)),
            ["ScheduleShifts.GetScheduleShiftsPaged"] = PartsPaged,
            ["ScheduleShifts.GetScheduleShift"] = async c => await c.RunIf(await ReadsPart(c, c.Required<int>("shiftId"))),
            ["ScheduleShifts.PostScheduleShift"] = async c =>
            {
                var part = c.Required<ScheduleShiftDto>("scheduleShiftDto");
                await c.RunIf(c.Scope.Changes(part.LocationId, part.PersonId) && await ChangesShift(c, part.ScheduleId));
            },
            ["ScheduleShifts.PutScheduleShift"] = async c =>
            {
                var part = c.Required<ScheduleShiftDto>("scheduleShiftDto");
                await c.RunIf(c.Scope.Changes(part.LocationId, part.PersonId)
                    && await ChangesPart(c, c.Required<int>("shiftId")) && await ChangesShift(c, part.ScheduleId));
            },
            ["ScheduleShifts.DeleteScheduleShift"] = async c => await c.RunIf(await ChangesPart(c, c.Required<int>("shiftId"))),
            ["ScheduleShifts.GetReplacementCandidatesForShift"] = async c =>
            {
                if (!await ReadsPart(c, c.Required<int>("shiftId"))) c.Answer(new NotFoundResult());
                else await c.Keep<ReplacementCandidateDto>(p => c.Scope.SeesPerson(p.PersonId));
            },
            ["ScheduleShifts.GetReplacementCandidatesByWindow"] = async c =>
            {
                if (c.Arg<int>("locationId") is var site and > 0 && !c.Scope.Sees(site)) c.Answer(new NotFoundResult());
                else await c.Keep<ReplacementCandidateDto>(p => c.Scope.SeesPerson(p.PersonId));
            },

            // Planning and the assistant
            ["ShiftPlanning.Planning"] = Open,
            ["ShiftPlanning.Check"] = async c =>
            {
                foreach (var draft in c.Required<ShiftCheckRequest>("request").Shifts ?? new())
                {
                    if (!c.Scope.Changes(draft.LocationId, draft.PersonId)
                        || (draft.ScheduleId is > 0 and var stored && !await ChangesShift(c, stored)))
                    {
                        c.Answer(new NotFoundResult());
                        return;
                    }
                }
                await c.Run();
            },
            ["ShiftPlanning.Candidates"] = async c =>
            {
                var draft = c.Required<ShiftDraftDto>("shift");
                if (!c.Scope.Sees(draft.LocationId) || (draft.ScheduleId is > 0 and var stored && !await ChangesShift(c, stored)))
                    c.Answer(new NotFoundResult());
                else await c.Keep<ShiftCandidateDto>(p => c.Scope.SeesPerson(p.PersonId));
            },
            ["ShiftPlanning.GetSeatRules"] = c => c.Keep<SeatRuleDto>(r => c.Scope.Sees(r.LocationId)),
            ["ShiftPlanning.PutSeatRule"] = c => c.RunIf(c.Scope.Sees(c.Required<int>("locationId"))),

            // Punches
            ["ShiftEvents.GetShiftEventsByCompanyId"] = c => c.Keep<ShiftEventDto>(e => ReadsPunch(c, e)),
            ["ShiftEvents.GetShiftEventsByEventType"] = c => c.Keep<ShiftEventDto>(e => ReadsPunch(c, e)),
            ["ShiftEvents.GetShiftEventsByPersonId"] = c => c.Keep<ShiftEventDto>(e => ReadsPunch(c, e)),
            ["ShiftEvents.GetShiftEvent"] = async c =>
            {
                var found = await Punch(c, c.Required<Guid>("eventLogId"));
                await c.RunIf(found != null && c.Scope.ReadsRecord(SiteOf(found.LocationId, found.EventObject), found.PersonId));
            },
            ["ShiftEvents.CreateShiftEvent"] = async c =>
            {
                var punch = c.Required<ShiftEventDto>("shiftEventDto");
                var caller = await c.Service<IPunchCallerService>().ResolveAsync(c.User, c.CompanyId);
                // Their own clock works at any site, and somebody who may only punch for themselves is refused by the
                // punch rules in their own words.
                await c.RunIf(!caller.MayCorrect || caller.PersonId == punch.PersonId
                    || ChangesPunch(c, punch.LocationId, punch.EventObject, punch.PersonId));
            },
            ["ShiftEvents.UpdateShiftEvent"] = async c =>
            {
                var punch = c.Required<ShiftEventDto>("shiftEventDto");
                await c.RunIf(ChangesPunch(c, punch.LocationId, punch.EventObject, punch.PersonId)
                    && await ChangesStoredPunch(c, c.Required<Guid>("eventLogId")));
            },
            ["ShiftEvents.ReviewGeofenceFlag"] = async c => await c.RunIf(await ChangesStoredPunch(c, c.Required<Guid>("eventLogId"))),
            ["ShiftEvents.DeleteShiftEvent"] = async c => await c.RunIf(await ChangesStoredPunch(c, c.Required<Guid>("eventLogId"))),
            ["NfcPunch.Punch"] = Open,
            ["PhonePunch.Punch"] = Open,
            ["KioskRefusedPunches.GetAll"] = Open, // filtered before paging, in the service
            ["KioskRefusedPunches.Accept"] = async c => await c.RunIf(await ChangesRefused(c, c.Required<int>("refusedPunchId"))),
            ["KioskRefusedPunches.Reviewed"] = async c => await c.RunIf(await ChangesRefused(c, c.Required<int>("refusedPunchId"))),

            // Hours and approvals
            ["ScheduleShiftSummaries.Get"] = c => c.Keep<ScheduleShiftSummaryDto>(r => c.Scope.IsOwn(r.PersonId)
                || (c.Scope.SeesPerson(r.PersonId) && (r.LocationId == 0 || c.Scope.Sees(r.LocationId)))),
            ["ScheduleShiftSummaries.GetOvertimeOutlook"] = c => c.Change<OvertimeOutlookDto>(o =>
                o with { People = o.People.Where(p => c.Scope.SeesPerson(p.PersonId)).ToList() }),
            ["ScheduleShiftSummaries.GetPayPeriods"] = Open,
            ["TimesheetDays.Get"] = async c =>
            {
                var (person, day) = (c.Required<int>("personId"), c.Required<DateOnly>("day"));
                await c.RunIf(c.Scope.IsOwn(person) || (c.Scope.SeesPerson(person) && await OnlyAtMySites(c, person, day)));
            },
            ["TimesheetDays.Correct"] = async c =>
            {
                var (person, day) = (c.Required<int>("personId"), c.Required<DateOnly>("day"));
                var shifts = c.Required<CorrectTimesheetDayRequest>("request").Shifts ?? new();
                await c.RunIf(c.Scope.SeesPerson(person) && await OnlyAtMySites(c, person, day)
                    && shifts.All(s => s.LocationId == null || c.Scope.Sees(s.LocationId)));
            },
            ["ShiftSummaryApprovals.Upsert"] = async c =>
            {
                var request = c.Required<UpdateShiftSummaryApprovalRequest>("request");
                await c.RunIf(c.Scope.SeesPerson(request.PersonId) && await OnlyAtMySites(c, request.PersonId, DateOnly.FromDateTime(request.Day)));
            },

            // Time off
            ["TimeOffRequests.GetTimeOffRequests"] = c => c.Keep<TimeOffRequestDto>(t => c.Scope.SeesPerson(t.PersonId)),
            ["TimeOffRequests.GetTimeOffRequest"] = async c => await c.RunIf(await SeesTimeOff(c, c.Required<int>("requestId"))),
            ["TimeOffRequests.CreateTimeOffRequest"] = c => c.RunIf(c.Scope.SeesPerson(c.Required<CreateTimeOffRequestDto>("dto").PersonId)),
            ["TimeOffRequests.ApproveTimeOffRequest"] = async c => await c.RunIf(await SeesTimeOff(c, c.Required<int>("requestId"))),
            ["TimeOffRequests.CancelTimeOffRequest"] = async c => await c.RunIf(await SeesTimeOff(c, c.Required<int>("requestId"))),
            ["Pto.GetBalance"] = c => c.RunIf(c.Scope.SeesPerson(c.Required<int>("personId"))),

            // Replacements
            ["ReplacementRequests.CreateReplacementRequest"] = async c =>
                await c.RunIf(await ReadsShift(c, c.Required<CreateReplacementRequestDto>("dto").ShiftId)),
            // An open request is an offer to whoever can take it.
            ["ReplacementRequests.GetReplacementRequest"] = async c => await c.RunIf(await IsOffered(c) || await ReadsReplacement(c)),
            ["ReplacementRequests.NotifyReplacementCandidates"] = async c =>
            {
                var told = c.Required<NotifyReplacementDto>("dto");
                await c.RunIf(await ReadsReplacement(c) && told.PersonIds.All(c.Scope.SeesPerson));
            },
            ["ReplacementRequests.AcceptReplacementRequest"] = async c =>
            {
                var person = c.Required<AcceptReplacementDto>("dto").PersonId;
                // Taking an open shift oneself is what any employee may do.
                await c.RunIf(c.Scope.IsOwn(person) || (c.Scope.SeesPerson(person) && await ReadsReplacement(c)));
            },
            ["ReplacementRequests.CancelReplacementRequest"] = async c => await c.RunIf(await ReadsReplacement(c)),

            // People
            ["People.GetPeople"] = PeoplePaged,
            ["People.GetPeopleWithUnpublishedSchedules"] = c => c.Keep<UnpublishedSchedulePersonDto>(p => c.Scope.SeesPerson(p.PersonId)),
            ["People.GetPerson"] = SeesRoutePerson,
            ["People.GetPersonStatus"] = SeesRoutePerson,
            ["People.GetPersonStatusShiftWork"] = SeesRoutePerson,
            ["People.GetInviteStatus"] = SeesRoutePerson,
            // Their own profile, status and phone.
            ["People.PutPerson"] = OwnRoutePerson,
            ["People.PatchPerson"] = OwnRoutePerson,
            ["People.UpdatePersonStatus"] = OwnRoutePerson,
            ["People.UpdatePersonStatusShiftWork"] = OwnRoutePerson,
            ["People.VerifyPin"] = Open,
            ["People.CompleteInvite"] = Open,
            ["PersonCrews.GetPersonCrews"] = SeesRoutePerson,
            ["DeviceTokens.GetDeviceTokens"] = OwnRoutePerson,
            ["DeviceTokens.RegisterDeviceToken"] = OwnRoutePerson,
            ["DeviceTokens.DeleteDeviceToken"] = OwnRoutePerson,
            ["Credentials.GetCredentials"] = c => c.Keep<CredentialDto>(x => c.Scope.SeesPerson(x.PersonId)),
            ["Credentials.GetCredentialsByPerson"] = SeesRoutePerson,
            ["Credentials.GetCredential"] = async c =>
            {
                var id = c.Required<Guid>("credentialId");
                var person = await c.Db.Credentials.AsNoTracking().Where(x => x.CompanyId == c.CompanyId && x.CredentialId == id)
                    .Select(x => (int?)x.PersonId).FirstOrDefaultAsync();
                await c.RunIf(person != null && c.Scope.SeesPerson(person.Value));
            },
            ["Credentials.GetExpiring"] = c => c.Change<ExpiringCredentialsSummaryDto>(summary =>
            {
                var items = summary.Items.Where(x => c.Scope.SeesPerson(x.PersonId)).ToList();
                var expired = items.Count(x => x.ExpiryDate < DateTime.UtcNow.Date);
                return new ExpiringCredentialsSummaryDto { ExpiredCount = expired, ExpiringSoonCount = items.Count - expired, Items = items };
            }),
            ["Crews.GetCrews"] = Open,
            ["Crews.GetCrew"] = Open,
            ["Crews.GetCrewMembers"] = c => c.Keep<CrewMemberDto>(p => c.Scope.SeesPerson(p.PersonId)),
            ["Crews.GetCrewAvailability"] = c => c.Keep<CrewMemberAvailabilityDto>(p => c.Scope.SeesPerson(p.PersonId)),

            // Sites
            ["Locations.GetLocations"] = c => c.KeepOrNotFound<LocationDto>(l => c.Scope.Reads(l.LocationId)),
            ["Locations.GetLocation"] = c => c.RunIf(c.Scope.Reads(c.Required<int>("locationId"))),
            ["Locations.GetActiveSiteStatus"] = c => c.Keep<ActiveSiteStatusDto>(s => c.Scope.Sees(s.LocationId)),
            ["Locations.GetNfcTagLinks"] = c => c.Keep<NfcTagLinkDto>(s => c.Scope.Sees(s.LocationId)),
            ["Locations.RegenerateNfcTag"] = c => c.RunIf(c.Scope.Sees(c.Required<int>("locationId"))),
            ["Locations.EnsureNfcTag"] = c => c.RunIf(c.Scope.Sees(c.Required<int>("locationId"))),
            ["Areas.GetAreas"] = c => c.Keep<AreaDto>(a => c.Scope.Reads(a.LocationId)),
            ["Areas.GetArea"] = async c =>
            {
                var id = c.Required<int>("areaId");
                var site = await c.Db.Areas.AsNoTracking().Where(a => a.CompanyId == c.CompanyId && a.AreaId == id)
                    .Select(a => (int?)a.LocationId).FirstOrDefaultAsync();
                await c.RunIf(site != null && c.Scope.Reads(site));
            },
            ["Attendance.GetNow"] = c => c.Change<AttendanceNowDto>(now => now with
            {
                NotArrived = now.NotArrived.Where(p => Missing(c, p)).ToList(),
                NotOut = now.NotOut.Where(p => Missing(c, p)).ToList(),
            }),

            // Daily reports: the foreman's part is optional, the manager approves with or without it.
            ["DailyReports.GetReports"] = c => c.RunIf(c.Scope.Sees(c.Required<int>("locationId"))),
            ["DailyReports.GetReport"] = c => c.RunIf(c.Scope.Sees(c.Required<int>("locationId"))),
            ["DailyReports.UpdateReport"] = ReportAtSite,
            ["DailyReports.ApproveReport"] = ReportAtSite,
            ["DailyReports.AddMedia"] = ReportAtSite,
            ["DailyReports.RemoveMedia"] = ReportAtSite,

            // What is published to the company or to a site. Lists are filtered before paging, in the controller.
            ["Bulletins.GetBulletins"] = Open,
            ["Bulletins.GetUnread"] = c => c.Keep<BulletinDto>(b => c.Scope.ReadsContent(b.LocationId)),
            ["Bulletins.GetBulletin"] = BulletinAtSite,
            ["Bulletins.MarkAsRead"] = BulletinAtSite,
            ["Safety.GetContents"] = Open,
            ["Safety.GetPending"] = c => c.Keep<SafetyContentDto>(s => c.Scope.ReadsContent(s.LocationId)),
            ["Safety.GetContent"] = SafetyAtSite,
            ["Safety.Acknowledge"] = SafetyAtSite,
            ["Documents.GetDocuments"] = Open,
            ["Documents.GetDocument"] = async c =>
            {
                var id = c.Required<Guid>("documentId");
                var found = await c.Db.Documents.AsNoTracking().Where(d => d.CompanyId == c.CompanyId && d.DocumentId == id)
                    .Select(d => new { d.LocationId }).FirstOrDefaultAsync();
                await c.RunIf(found != null && c.Scope.ReadsContent(found.LocationId));
            },

            // The tablet's routes say themselves who may use them; a session on them adds nothing to see about others.
            ["Kiosk.GetKioskLanguage"] = Open,
            ["Kiosk.GetKioskQuestions"] = Open,
            ["Kiosk.Activate"] = Open,
            ["Kiosk.PostKioskAnswers"] = Open,
            ["Kiosk.GetKioskEmployees"] = Open,
            ["Kiosk.GetKioskConfig"] = Open,
            ["Kiosk.GetKioskLocations"] = Open,
            ["Kiosk.ClockFromKiosk"] = Open,
            ["Kiosk.GetPostClockout"] = Open,
            ["Kiosk.MarkBulletinRead"] = Open,
            ["Kiosk.AcknowledgeSafety"] = Open,
            ["Kiosk.OpenTabletAdmin"] = Open,
            ["Kiosk.VerifyAdminPassword"] = Open,
            ["KioskPhotos.Upload"] = Open,

            // Sample data is the company's, not anybody's hours or sites; its own permission guards it.
            ["Sandbox.GetStatus"] = Open,
            ["Sandbox.HideSandboxData"] = Open,
            ["Sandbox.ResetSandboxData"] = Open,
            ["Sandbox.DeleteSandboxData"] = Open,

            // What anybody signed in to the company reads, and their own account.
            ["Company.GetCompany"] = Open,
            ["CompanySettings.GetSettings"] = Open,
            ["CostCodes.GetCostCodes"] = Open,
            ["CostCodes.GetCostCode"] = Open,
            ["TaskShifts.GetTaskShifts"] = Open,
            ["TaskShifts.GetTaskShift"] = Open,
            ["KioskQuestions.GetAll"] = Open,
            ["KioskQuestions.GetById"] = Open,
            ["CompanyUsers.GetMyClaims"] = Open,
            ["CompanyUsers.SetMyTheme"] = Open,
            ["CompanyUsers.GetCompanyUser"] = async c =>
            {
                if (c.Required<string>("uid") == c.Scope.Uid) await c.Run();
                else c.Answer(SiteCall.Closed());
            },
            ["SiteAccess.Mine"] = Open,
        };

        private static int? SiteOf(int? column, string? eventObject) => column ?? PunchMarks.Read(eventObject).LocationId;

        private static bool ReadsPunch(SiteCall c, ShiftEventDto punch)
        {
            var site = SiteOf(punch.LocationId, punch.EventObject);
            // A punch with no site belongs to whoever made it.
            return c.Scope.IsOwn(punch.PersonId) || (site == null ? c.Scope.SeesPerson(punch.PersonId) : c.Scope.Sees(site));
        }

        private static bool ChangesPunch(SiteCall c, int? column, string? eventObject, int person)
        {
            var site = SiteOf(column, eventObject);
            return c.Scope.SeesPerson(person) && (site == null || c.Scope.Sees(site));
        }

        private static Task<ShiftEvent?> Punch(SiteCall c, Guid id) =>
            c.Db.ShiftEvents.AsNoTracking().FirstOrDefaultAsync(e => e.CompanyId == c.CompanyId && e.EventLogId == id);

        private static async Task<bool> ChangesStoredPunch(SiteCall c, Guid id) =>
            await Punch(c, id) is { } found && ChangesPunch(c, found.LocationId, found.EventObject, found.PersonId);

        private static async Task<bool> ChangesRefused(SiteCall c, int id)
        {
            var found = await c.Db.KioskRefusedPunches.AsNoTracking()
                .FirstOrDefaultAsync(p => p.CompanyId == c.CompanyId && p.KioskRefusedPunchId == id);
            return found != null && c.Scope.Sees(found.LocationId) && c.Scope.SeesPerson(found.PersonId);
        }

        private static Task<Schedule?> Shift(SiteCall c, int id) =>
            c.Db.Schedules.AsNoTracking().FirstOrDefaultAsync(s => s.CompanyId == c.CompanyId && s.ScheduleId == id);

        private static int Holder(string? person) => int.TryParse(person, out var id) ? id : 0;

        private static async Task<bool> ReadsShift(SiteCall c, int id) =>
            await Shift(c, id) is { } found && c.Scope.ReadsRecord(found.LocationId, Holder(found.PersonId));

        /// <summary>The shift and every part of it: deleting or moving a shift takes its parts along.</summary>
        private static async Task<bool> ChangesShift(SiteCall c, int id)
        {
            if (await Shift(c, id) is not { } found || !c.Scope.Changes(found.LocationId, Holder(found.PersonId))) return false;
            var parts = await c.Db.ScheduleShifts.AsNoTracking()
                .Where(p => p.CompanyId == c.CompanyId && p.ScheduleId == id && p.Status != "void")
                .Select(p => new { p.LocationId, p.PersonId }).ToListAsync();
            return parts.All(p => c.Scope.Changes(p.LocationId, p.PersonId));
        }

        private static Task<ScheduleShift?> Part(SiteCall c, int id) =>
            c.Db.ScheduleShifts.AsNoTracking().FirstOrDefaultAsync(s => s.CompanyId == c.CompanyId && s.ScheduleShiftId == id);

        private static async Task<bool> ReadsPart(SiteCall c, int id) =>
            await Part(c, id) is { } found && c.Scope.ReadsRecord(found.LocationId, found.PersonId);

        private static async Task<bool> ChangesPart(SiteCall c, int id) =>
            await Part(c, id) is { } found && c.Scope.Changes(found.LocationId, found.PersonId);

        private static Task<bool> IsOffered(SiteCall c)
        {
            var id = c.Required<int>("requestId");
            return c.Db.ReplacementRequests.AsNoTracking().AnyAsync(r => r.CompanyId == c.CompanyId && r.RequestId == id && r.Status == "Open");
        }

        private static async Task<bool> ReadsReplacement(SiteCall c)
        {
            var id = c.Required<int>("requestId");
            var shift = await c.Db.ReplacementRequests.AsNoTracking().Where(r => r.CompanyId == c.CompanyId && r.RequestId == id)
                .Select(r => (int?)r.ShiftId).FirstOrDefaultAsync();
            return shift != null && await ReadsShift(c, shift.Value);
        }

        /// <summary>A day's approval and correction cover every site worked that day.</summary>
        private static async Task<bool> OnlyAtMySites(SiteCall c, int person, DateOnly day)
        {
            var date = day.ToDateTime(TimeOnly.MinValue);
            var rows = await c.Service<IScheduleShiftSummaryService>().GetScheduleShiftSummary(c.CompanyId, date, date, null, person);
            return rows.All(r => r.LocationId == 0 || c.Scope.Sees(r.LocationId));
        }

        private static async Task<bool> SeesTimeOff(SiteCall c, int id)
        {
            var person = await c.Db.TimeOffRequests.AsNoTracking().Where(t => t.CompanyId == c.CompanyId && t.TimeOffRequestId == id)
                .Select(t => (int?)t.PersonId).FirstOrDefaultAsync();
            return person != null && c.Scope.SeesPerson(person.Value);
        }

        private static bool Missing(SiteCall c, MissingPunchDto p) =>
            c.Scope.SeesPerson(p.PersonId) && (p.LocationId == null || c.Scope.Sees(p.LocationId));

        private static Task SeesRoutePerson(SiteCall c) => c.RunIf(c.Scope.SeesPerson(c.Required<int>("personId")));

        private static Task OwnRoutePerson(SiteCall c) => c.RunIf(c.Scope.IsOwn(c.Required<int>("personId")));

        private static async Task ReportAtSite(SiteCall c)
        {
            var (site, id) = (c.Required<int>("locationId"), c.Required<Guid>("reportId"));
            await c.RunIf(c.Scope.Sees(site) && await c.Db.LocationDailyReports.AsNoTracking()
                .AnyAsync(r => r.CompanyId == c.CompanyId && r.ReportId == id && r.LocationId == site));
        }

        private static async Task BulletinAtSite(SiteCall c)
        {
            var id = c.Required<Guid>("bulletinId");
            var found = await c.Db.Bulletins.AsNoTracking().Where(b => b.CompanyId == c.CompanyId && b.BulletinId == id)
                .Select(b => new { b.LocationId }).FirstOrDefaultAsync();
            await c.RunIf(found != null && c.Scope.ReadsContent(found.LocationId));
        }

        private static async Task SafetyAtSite(SiteCall c)
        {
            var id = c.Required<Guid>("safetyContentId");
            var found = await c.Db.SafetyContents.AsNoTracking().Where(s => s.CompanyId == c.CompanyId && s.SafetyContentId == id)
                .Select(s => new { s.LocationId }).FirstOrDefaultAsync();
            await c.RunIf(found != null && c.Scope.ReadsContent(found.LocationId));
        }

        private static DateTime? Date(SiteCall c, string name) =>
            DateTime.TryParse(c.Arg<string>(name), out var parsed) ? parsed : null;

        private static (int Page, int Size) Paging(SiteCall c, int normal, int most)
        {
            var page = c.Arg<int>("page");
            var size = c.Arg<int>("pageSize");
            return (page < 1 ? 1 : page, size < 1 ? normal : Math.Min(size, most));
        }

        private static OkObjectResult Page<T>(IReadOnlyList<T> all, int page, int size) => new(new PagedResultDto<T>
        {
            Items = all.Skip((page - 1) * size).Take(size).ToList(),
            TotalCount = all.Count,
            Page = page,
            PageSize = size,
        });

        private static async Task SchedulesPaged(SiteCall c)
        {
            var (items, _) = await c.Service<IScheduleService>().GetSchedulesPaged(c.CompanyId, c.Arg<int?>("personId"), c.Arg<int?>("locationId"),
                Date(c, "startDate"), Date(c, "endDate"), c.Arg<string>("searchQuery")!, 1, int.MaxValue, c.Arg<bool>("includeVoided"));
            var mine = c.Service<IMapper>().Map<List<ScheduleDto>>(items).Where(s => c.Scope.ReadsRecord(s.LocationId, s.PersonId)).ToList();
            var (page, size) = Paging(c, 200, 1000);
            c.Answer(Page<ScheduleDto>(mine, page, size));
        }

        private static async Task PartsPaged(SiteCall c)
        {
            var (items, _) = await c.Service<IScheduleShiftService>().GetPaged(c.CompanyId, c.Arg<int?>("personId"), c.Arg<int?>("locationId"),
                c.Arg<int?>("areaId"), Date(c, "startDate"), Date(c, "endDate"), 1, int.MaxValue);
            var mine = c.Service<IMapper>().Map<List<ScheduleShiftDto>>(items).Where(s => c.Scope.ReadsRecord(s.LocationId, s.PersonId)).ToList();
            var (page, size) = Paging(c, 200, 1000);
            c.Answer(Page<ScheduleShiftDto>(mine, page, size));
        }

        private static async Task PeoplePaged(SiteCall c)
        {
            var all = await c.Service<IPeopleService>().GetAll(c.CompanyId, 1, int.MaxValue, c.Arg<string>("searchQuery") ?? string.Empty);
            var page = Math.Max(c.Arg<int>("pageNumber"), 1);
            var size = c.Arg<int>("pageSize") is var asked and > 0 ? asked : 10;
            var mine = all.Where(p => c.Scope.SeesPerson(p.PersonId)).Skip((page - 1) * size).Take(size).ToList();
            foreach (var person in mine)
            {
                if (await c.Service<IShiftEventService>().EnsureAutoClockOutForPersonAsync(c.CompanyId, person.PersonId))
                    person.StatusShiftWork = "OffShift";
            }
            c.Answer(mine.Count == 0
                ? new NotFoundObjectResult($"No people found for company {c.CompanyId}.")
                : new OkObjectResult(c.Service<IMapper>().Map<List<PersonDto>>(mine)));
        }
    }
}
