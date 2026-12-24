using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    /// <param name="Problem">not_found, changed, reason, times, future, overlap, break, location, long, overnight or nothing; null when saved.</param>
    public record TimesheetDayResult(TimesheetDayDto? Day, string? Problem = null);

    public interface ITimesheetDayService
    {
        Task<TimesheetDayDto?> GetAsync(string companyId, int personId, DateOnly day);
        Task<TimesheetDayResult> CorrectAsync(string companyId, int personId, DateOnly day, CorrectTimesheetDayRequest request, ActingPerson actor);
        /// <summary>Turns a held tablet punch into a punch. Null when done, else not_found, done, future, overlap, long or overnight.</summary>
        Task<string?> AcceptTabletPunchAsync(string companyId, int refusedPunchId, string reason, ActingPerson actor, bool confirmed = false);
    }

    /// <summary>Reads and corrects the clock times of one person's day. Everything is saved together with who did it and why.</summary>
    public class TimesheetDayService : ITimesheetDayService
    {
        private const string TimeFormat = "HH:mm";
        private static readonly TimeSpan MaxUnconfirmed = TimeSpan.FromHours(16);

        private readonly ShiftWorkContext _context;
        private readonly IWorkedTimeService _workedTime;
        private readonly ICompanyTimeZoneService _companyZone;
        private readonly IPeopleService _people;
        private readonly IPlannedShiftService _planned;
        private readonly TimeProvider _time;

        public TimesheetDayService(ShiftWorkContext context, IWorkedTimeService workedTime, ICompanyTimeZoneService companyZone, IPeopleService people,
            IPlannedShiftService planned, TimeProvider time)
        {
            _planned = planned;
            _context = context;
            _workedTime = workedTime;
            _companyZone = companyZone;
            _people = people;
            _time = time;
        }

        private sealed record Site(string Name, TimeZoneInfo Zone);

        private sealed record Edited(AttributedShift? Was, CorrectedShiftDto Now, DateTime? In, DateTime? Out, TimeZoneInfo Zone);

        public async Task<TimesheetDayDto?> GetAsync(string companyId, int personId, DateOnly day)
        {
            var name = await _context.Persons.AsNoTracking()
                .Where(p => p.PersonId == personId && p.CompanyId == companyId).Select(p => p.Name).FirstOrDefaultAsync();
            if (name == null) return null;

            var zone = ZoneOf(await LoadSitesAsync(companyId), await _companyZone.GetAsync(companyId));
            var shifts = await _workedTime.GetAsync(companyId, day, day, personId);
            var corrections = await _context.PunchCorrections.AsNoTracking()
                .Where(c => c.CompanyId == companyId && c.PersonId == personId && c.Day == day)
                .OrderByDescending(c => c.CorrectedAt)
                .Select(c => new TimesheetCorrectionDto(DateTime.SpecifyKind(c.CorrectedAt, DateTimeKind.Utc), c.CorrectedByName, c.Reason, c.Before, c.After))
                .ToListAsync();

            var ids = shifts.SelectMany(s => new[] { s.Shift.ClockInId, s.Shift.ClockOutId }).OfType<Guid>().ToList();
            var punches = await _context.ShiftEvents.AsNoTracking()
                .Where(e => e.CompanyId == companyId && ids.Contains(e.EventLogId))
                .ToDictionaryAsync(e => e.EventLogId);

            var settings = await _context.CompanySettings.AsNoTracking().Where(c => c.CompanyId == companyId)
                .Select(c => (int?)c.AutoDeductBreakMinutes).FirstOrDefaultAsync();
            var breakRule = (await BreakRules.ForAsync(_context, companyId, settings ?? new CompanySettings().AutoDeductBreakMinutes))(day);

            return new TimesheetDayDto(personId, name, day, ShiftSummaryApprovalService.Fingerprint(shifts), shifts.Select(s => new TimesheetShiftDto(
                s.Shift.ClockInId, s.Shift.ClockOutId, s.LocationId,
                Wall(s.Shift.InUtc, zone(s.Shift.LocationId)), Wall(s.Shift.OutUtc, zone(s.Shift.LocationId)),
                BreakOf(s), s.Shift.BreakAutoDeducted, s.Shift.WorkedMinutes, ScheduleShiftSummaryService.IssueFor(new[] { s.Shift }),
                NotesOf(s.Shift, punches), PhotosOf(s.Shift, punches, zone(s.Shift.LocationId)),
                s.Shift.BreakFromRule && breakRule.DependsOnHours)).ToList(), corrections,
                await AnswersAsync(companyId, shifts, zone));
        }

        private static List<PunchPhotoDto> PhotosOf(WorkedShift shift, IReadOnlyDictionary<Guid, ShiftEvent> punches, TimeZoneInfo zone) =>
            new[] { (shift.ClockInId, PunchTypes.ClockIn), (shift.ClockOutId, PunchTypes.ClockOut) }
                .Where(p => p.Item1 is { } id && punches.ContainsKey(id))
                .Select(p => punches[p.Item1!.Value] is var punch
                    ? new PunchPhotoDto(p.Item2, punch.PhotoUrl, TakenAt(punch, zone))
                    : null!)
                .ToList();

        /// <summary>The clock reading when the photo was taken, when a correction has since said another time.</summary>
        private static string? TakenAt(ShiftEvent punch, TimeZoneInfo zone)
        {
            if (punch.PhotoUrl == null || Data(punch.EventObject)[PhotoAtKey] is not JsonValue value || !value.TryGetValue<string>(out var text) ||
                !DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)) return null;
            var taken = Wall(at, zone);
            return taken == Wall(punch.EventDate, zone) ? null : taken;
        }

        // Only what a device sent and nobody has typed over: a time entered by hand is always "late".
        private static List<PunchNoteDto> NotesOf(WorkedShift shift, IReadOnlyDictionary<Guid, ShiftEvent> punches)
        {
            var notes = new List<PunchNoteDto>();
            foreach (var (id, type) in new[] { (shift.ClockInId, PunchTypes.ClockIn), (shift.ClockOutId, PunchTypes.ClockOut) })
            {
                if (id is not { } key || !punches.TryGetValue(key, out var punch) || punch.KioskDevice == null) continue;
                if (PunchMarks.Read(punch.EventObject).Manual) continue;
                var data = Data(punch.EventObject);

                int? moved = data["clockCorrectedSeconds"] is JsonValue value && value.TryGetValue<long>(out var seconds)
                    ? (int)Math.Round(seconds / 60.0) : null;
                var hours = punch.CreatedAt is { } arrived ? (int)(arrived - punch.EventDate).TotalHours : 0;
                if (moved != null || hours >= 1) notes.Add(new PunchNoteDto(type, moved, hours >= 1 ? hours : null));
            }
            return notes;
        }

        private async Task<List<TimesheetAnswerDto>> AnswersAsync(string companyId, IReadOnlyList<AttributedShift> shifts, Func<int?, TimeZoneInfo> zone)
        {
            var times = shifts
                .SelectMany(s => new[] { (Id: s.Shift.ClockInId, Utc: s.Shift.InUtc, Site: s.Shift.LocationId), (Id: s.Shift.ClockOutId, Utc: s.Shift.OutUtc, Site: s.Shift.LocationId) })
                .Where(p => p.Id != null)
                .ToDictionary(p => p.Id!.Value, p => (p.Utc, Wall: Wall(p.Utc, zone(p.Site))));
            var punches = times.Keys.ToList();
            var answers = await _context.KioskAnswers.AsNoTracking().Where(a => punches.Contains(a.ShiftEventId)).ToListAsync();
            var questions = await KioskAnswers.QuestionsAsync(_context, answers.Select(a => a.KioskQuestionId));
            return answers
                .Select(a => (Answer: a, Question: questions.GetValueOrDefault(a.KioskQuestionId), At: times[a.ShiftEventId]))
                .Where(a => a.Question == null || KioskAnswers.SameCompany(a.Question.CompanyId, companyId))
                // By the instant, not the clock reading: a night shift ends at an earlier hour than it starts.
                .OrderBy(a => a.At.Utc).ThenBy(a => a.Question?.DisplayOrder ?? int.MinValue).ThenBy(a => a.Answer.KioskAnswerId)
                .Select(a => new TimesheetAnswerDto(a.At.Wall, a.Answer.QuestionText ?? a.Question?.QuestionText, a.Answer.AnswerText, a.Question?.QuestionType))
                .ToList();
        }

        public async Task<TimesheetDayResult> CorrectAsync(string companyId, int personId, DateOnly day, CorrectTimesheetDayRequest request, ActingPerson actor)
        {
            if (!await _context.Persons.AnyAsync(p => p.PersonId == personId && p.CompanyId == companyId)) return Refuse("not_found");
            var reason = request.Reason?.Trim() ?? string.Empty;
            if (reason.Length < 3) return Refuse("reason");

            var near = await _workedTime.GetAsync(companyId, day.AddDays(-1), day.AddDays(1), personId);
            var before = near.Where(s => s.Shift.Day == day).ToList();
            if (request.Version != ShiftSummaryApprovalService.Fingerprint(before)) return Refuse("changed");

            if (request.Shifts == null) return Refuse("times");

            var sites = await LoadSitesAsync(companyId);
            var zone = ZoneOf(sites, await _companyZone.GetAsync(companyId));

            var rows = new List<Edited>();
            foreach (var now in request.Shifts)
            {
                AttributedShift? was = null;
                if (now.ClockInId != null || now.ClockOutId != null)
                {
                    was = before.FirstOrDefault(s => s.Shift.ClockInId == now.ClockInId && s.Shift.ClockOutId == now.ClockOutId);
                    if (was == null || rows.Any(r => r.Was == was)) return Refuse("changed");
                }
                if (now.LocationId is { } id ? !sites.ContainsKey(id) : was == null) return Refuse("location");

                var moved = was != null && now.LocationId != null && now.LocationId != was.LocationId;
                var row = Read(was, now, day, zone(was == null || moved ? now.LocationId : was.Shift.LocationId));
                if (row == null) return Refuse("times");
                if (row.In > Now.AddMinutes(1) || row.Out > Now.AddMinutes(1)) return Refuse("future");
                if (now.BreakMinutes is { } pause && (pause < 0 || (row.In != null && row.Out != null && pause > (row.Out - row.In).Value.TotalMinutes))) return Refuse("break");
                rows.Add(row);
            }
            if (Overlap(rows.Select(r => (r.In, r.Out)).Concat(near.Where(s => s.Shift.Day != day).Select(s => (s.Shift.InUtc, s.Shift.OutUtc))))) return Refuse("overlap");

            var typed = rows.Where(r => r.In != null && r.Out != null && (r.In != r.Was?.Shift.InUtc || r.Out != r.Was?.Shift.OutUtc))
                .Select(r => (r.In!.Value, r.Out!.Value, r.Zone)).ToList();
            if (!request.Confirmed && await DoubtAsync(companyId, personId, typed) is { } doubt) return Refuse(doubt);

            if (!await ApplyAsync(companyId, personId, before, rows, actor)) return Refuse("nothing");

            string Describe(int? site, DateTime? start, DateTime? end, TimeZoneInfo tz, int? pause) =>
                $"{(site is { } s && sites.TryGetValue(s, out var found) ? found.Name + " " : "")}{Wall(start, tz) ?? "?"}–{Wall(end, tz) ?? "?"}{(pause is { } m ? $" ({m} min)" : "")}";
            var by = await NameOfAsync(actor);
            var beforeText = string.Join("; ", before.Select(s => Describe(s.LocationId, s.Shift.InUtc, s.Shift.OutUtc, zone(s.Shift.LocationId), BreakOf(s))));
            var afterText = string.Join("; ", rows.OrderBy(r => r.In ?? r.Out).Select(r => Describe(r.Now.LocationId ?? r.Was?.LocationId, r.In, r.Out, r.Zone, r.Now.BreakMinutes)));

            // Adding a missing clock-in can move the shift to the evening before: say so on both days.
            var days = rows.Where(r => r.In != null).Select(r => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(r.In!.Value, r.Zone))).Append(day).Distinct();
            foreach (var affected in days)
                _context.PunchCorrections.Add(new PunchCorrection
                {
                    PunchCorrectionId = Guid.NewGuid(), CompanyId = companyId, PersonId = personId, Day = affected, Reason = reason,
                    Before = beforeText, After = afterText, CorrectedAt = Now, CorrectedByName = by,
                    CorrectedByPersonId = actor.PersonId, CorrectedByCompanyUserId = actor.CompanyUserId,
                });
            await _context.SaveChangesAsync();
            await RefreshStatusAsync(companyId, personId);

            return new TimesheetDayResult(await GetAsync(companyId, personId, day));
        }

        /// <summary>Times set now that are more likely a slip than a shift: they need a second yes.</summary>
        private async Task<string?> DoubtAsync(string companyId, int personId, IReadOnlyList<(DateTime In, DateTime Out, TimeZoneInfo Zone)> shifts)
        {
            if (shifts.Any(s => s.Out - s.In > MaxUnconfirmed)) return "long";
            foreach (var shift in shifts)
            {
                var start = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(shift.In, shift.Zone));
                if (start == DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(shift.Out, shift.Zone))) continue;
                var planned = await _planned.GetAsync(companyId, start, start);
                if (!planned.Any(p => p.PersonId == personId && DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(p.EndUtc, shift.Zone)) > start))
                    return "overnight";
            }
            return null;
        }

        public async Task<string?> AcceptTabletPunchAsync(string companyId, int refusedPunchId, string reason, ActingPerson actor, bool confirmed = false)
        {
            var whose = await _context.KioskRefusedPunches.AsNoTracking()
                .Where(r => r.KioskRefusedPunchId == refusedPunchId && r.CompanyId == companyId)
                .Select(r => (int?)r.PersonId).FirstOrDefaultAsync();
            if (whose == null || !await _context.Persons.AnyAsync(p => p.PersonId == whose && p.CompanyId == companyId))
                return "not_found";
            await using var only = await DevicePunches.LockAsync(_context, companyId, whose.Value);
            // Read under the lock: deleting an account takes its photo and place away while holding it.
            var held = await _context.KioskRefusedPunches
                .FirstOrDefaultAsync(r => r.KioskRefusedPunchId == refusedPunchId && r.CompanyId == companyId);
            if (held == null) return "not_found";
            if (held.ReviewedAt != null || await _context.ShiftEvents.AnyAsync(e => e.EventLogId == held.EventLogId)) return "done";
            var at = DateTime.SpecifyKind(held.EventDate, DateTimeKind.Utc);
            if (at > Now.AddMinutes(1)) return "future";

            var sites = await LoadSitesAsync(companyId);
            var siteId = held.LocationId is { } id && sites.ContainsKey(id) ? held.LocationId : null;
            var zone = ZoneOf(sites, await _companyZone.GetAsync(companyId))(siteId);
            var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(at, zone));
            var near = await _workedTime.GetAsync(companyId, day.AddDays(-1), day.AddDays(1), held.PersonId);
            var type = PunchTypes.Normalize(held.EventType);
            // A break is inside its shift by nature; only the two ends of one can double the hours.
            var isBreak = BreakPunches.Contains(held.EventType);
            if (!isBreak && near.Any(s => s.Shift.InUtc < at && at < s.Shift.OutUtc)) return "overlap";

            if (isBreak && near.FirstOrDefault(s => s.Shift.InUtc < at && at < s.Shift.OutUtc) is { } around) day = around.Shift.Day;
            var open = type != PunchTypes.ClockOut ? null : near.LastOrDefault(s => s.Shift.OutUtc == null && s.Shift.InUtc < at &&
                at - s.Shift.InUtc < WorkedTimeCalculator.MaxShift);
            // A clock-out after midnight belongs to the day its shift started.
            if (open != null) day = open.Shift.Day;

            var closed = type != PunchTypes.ClockIn ? null : near.FirstOrDefault(s => s.Shift.InUtc == null && s.Shift.OutUtc > at &&
                s.Shift.OutUtc - at < WorkedTimeCalculator.MaxShift);
            var completed = open?.Shift.InUtc is { } began ? (In: began, Out: at, Zone: zone)
                : closed?.Shift.OutUtc is { } ended ? (In: at, Out: ended, Zone: zone)
                : ((DateTime In, DateTime Out, TimeZoneInfo Zone)?)null;
            if (!confirmed && completed is { } whole && await DoubtAsync(companyId, held.PersonId, new[] { whole }) is { } doubt) return doubt;

            var by = await NameOfAsync(actor);
            _context.ShiftEvents.Add(new ShiftEvent
            {
                EventLogId = held.EventLogId, CompanyId = companyId, PersonId = held.PersonId, EventType = type, EventDate = at,
                LocationId = siteId, PhotoUrl = held.PhotoUrl, GeoLocation = held.GeoLocation, KioskDevice = held.KioskDevice,
                CreatedAt = Now, CreatedBy = actor.CompanyUserId ?? actor.PersonId?.ToString(CultureInfo.InvariantCulture),
                EventObject = isBreak ? null : Mark(null, type, false, null),
            });
            if (held.AnswersJson != null)
                await KioskAnswers.AddAsync(_context, companyId, held.EventLogId, JsonSerializer.Deserialize<List<GivenAnswer>>(held.AnswersJson)!);

            var site = siteId is { } found ? sites[found].Name + " " : "";
            _context.PunchCorrections.Add(new PunchCorrection
            {
                PunchCorrectionId = Guid.NewGuid(), CompanyId = companyId, PersonId = held.PersonId, Day = day,
                Reason = !string.IsNullOrWhiteSpace(reason) ? reason.Trim()
                    : held.Tablet == DevicePunches.PhoneSource ? "Accepted phone punch" : "Accepted tablet punch",
                Before = string.Empty, After = isBreak ? $"{site}{Wall(at, zone)}" : type == PunchTypes.ClockIn ? $"{site}{Wall(at, zone)}–?" : $"{site}?–{Wall(at, zone)}",
                CorrectedAt = Now, CorrectedByName = by,
                CorrectedByPersonId = actor.PersonId, CorrectedByCompanyUserId = actor.CompanyUserId,
            });
            held.AcceptedAt = held.ReviewedAt = Now;
            held.AcceptedByName = by;
            held.AcceptedByPersonId = actor.PersonId;
            held.AcceptedByCompanyUserId = actor.CompanyUserId;
            try
            {
                await _context.SaveChangesAsync();
                if (only != null) await only.CommitAsync();
            }
            catch (DbUpdateException)
            {
                if (only != null) await only.RollbackAsync();
                // Somebody else accepted it at the same moment: the punch id can exist only once.
                _context.ChangeTracker.Clear();
                if (!await _context.ShiftEvents.AnyAsync(e => e.EventLogId == held.EventLogId)) throw;
                return "done";
            }
            await RefreshStatusAsync(companyId, held.PersonId);
            return null;
        }

        private DateTime Now => _time.GetUtcNow().UtcDateTime;

        private static TimesheetDayResult Refuse(string problem) => new(null, problem);

        /// <summary>The instants a row means, or null when its times make no sense.</summary>
        private static Edited? Read(AttributedShift? was, CorrectedShiftDto now, DateOnly day, TimeZoneInfo zone)
        {
            if (!TryTime(now.Start, out var start) || !TryTime(now.End, out var end)) return null;
            if (start == null && end == null) return null;
            // A recorded time is corrected or the shift is removed; it is never blanked.
            if (start == null && (was == null || was.Shift.InUtc != null)) return null;
            if (end == null && (was == null || was.Shift.OutUtc != null)) return null;

            if (start == null) return new Edited(was, now, null, Instant(was?.Shift.OutUtc, day, end!.Value, zone), zone);
            if (end == null) return new Edited(was, now, Instant(was?.Shift.InUtc, day, start.Value, zone), null, zone);
            if (start == end) return null;

            // The recorded clock-out stands: the start is the time before it, which can fall on another day.
            if (was?.Shift.OutUtc is { } recorded && Wall(recorded, zone) == now.End)
            {
                foreach (var startDay in was.Shift.InUtc == null ? new[] { day, day.AddDays(-1) } : new[] { day, day.AddDays(1) })
                {
                    var began = Instant(was.Shift.InUtc, startDay, start.Value, zone);
                    if (began < recorded && recorded - began < WorkedTimeCalculator.MaxShift) return new Edited(was, now, began, recorded, zone);
                }
                return null;
            }

            return new Edited(was, now, Instant(was?.Shift.InUtc, day, start.Value, zone),
                Instant(was?.Shift.OutUtc, end < start ? day.AddDays(1) : day, end.Value, zone), zone);
        }

        /// <summary>Keeps the recorded instant, seconds included, when it already reads as the time asked for.</summary>
        private static DateTime Instant(DateTime? recorded, DateOnly day, TimeOnly time, TimeZoneInfo zone)
        {
            if (recorded != null)
            {
                var wall = TimeZoneInfo.ConvertTimeFromUtc(recorded.Value, zone);
                if (DateOnly.FromDateTime(wall) == day && wall.Hour == time.Hour && wall.Minute == time.Minute) return recorded.Value;
            }
            return LineupTime.ToUtc(day, time, zone);
        }

        private static bool Overlap(IEnumerable<(DateTime? In, DateTime? Out)> shifts)
        {
            var ordered = shifts.Select(s => (Start: (s.In ?? s.Out)!.Value, End: (s.Out ?? s.In)!.Value)).OrderBy(s => s.Start).ThenBy(s => s.End).ToList();
            return ordered.Zip(ordered.Skip(1)).Any(pair => pair.Second.Start < pair.First.End);
        }

        /// <summary>False when the request changes nothing.</summary>
        private async Task<bool> ApplyAsync(string companyId, int personId, List<AttributedShift> before, List<Edited> rows, ActingPerson actor)
        {
            var ids = before.SelectMany(s => new[] { s.Shift.ClockInId, s.Shift.ClockOutId }).Where(id => id != null).Select(id => id!.Value).ToList();
            var punches = await _context.ShiftEvents.Where(e => e.CompanyId == companyId && ids.Contains(e.EventLogId)).ToDictionaryAsync(e => e.EventLogId);
            ShiftEvent? Find(Guid? id) => id is { } key ? punches.GetValueOrDefault(key) : null;

            var removed = before.Where(s => rows.All(r => r.Was != s)).ToList();
            foreach (var shift in removed)
            {
                _context.ShiftEvents.RemoveRange(new[] { Find(shift.Shift.ClockInId), Find(shift.Shift.ClockOutId) }.OfType<ShiftEvent>());
                if (shift.Shift.InUtc is not { } from || shift.Shift.OutUtc is not { } to) continue;
                // Its breaks go too, or a shift added later over the same hours would pick them up.
                _context.ShiftEvents.RemoveRange(await _context.ShiftEvents
                    .Where(e => e.CompanyId == companyId && e.PersonId == personId && e.EventDate >= from && e.EventDate <= to && BreakPunches.Contains(e.EventType))
                    .ToListAsync());
            }

            var changed = removed.Count > 0;
            foreach (var row in rows)
            {
                var site = row.Now.LocationId != null && row.Now.LocationId != row.Was?.LocationId ? row.Now.LocationId : null;
                var clockOut = Find(row.Was?.Shift.ClockOutId);
                var setBreak = row.In != null && row.Out != null && BreakChanges(row, clockOut);

                void Set(ShiftEvent? punch, string type, DateTime? was, DateTime? at, bool withBreak)
                {
                    if (at == null || (punch != null && was == at && site == null && !withBreak)) return;
                    if (punch == null)
                    {
                        punch = new ShiftEvent
                        {
                            EventLogId = Guid.NewGuid(), CompanyId = companyId, PersonId = personId, EventType = type,
                            LocationId = row.Now.LocationId ?? row.Was?.LocationId, CreatedAt = Now,
                            CreatedBy = actor.CompanyUserId ?? actor.PersonId?.ToString(CultureInfo.InvariantCulture),
                            Description = type == PunchTypes.ClockIn ? "Manual clock-in" : "Manual clock-out",
                        };
                        _context.ShiftEvents.Add(punch);
                    }
                    if (punch.PhotoUrl != null && punch.EventDate != at.Value) punch.EventObject = KeepPhotoTime(punch);
                    punch.EventDate = at.Value;
                    if (site != null) punch.LocationId = site;
                    punch.EventObject = Mark(punch.EventObject, type, withBreak, row.Now.BreakMinutes);
                    changed = true;
                }

                Set(Find(row.Was?.Shift.ClockInId), PunchTypes.ClockIn, row.Was?.Shift.InUtc, row.In, false);
                Set(clockOut, PunchTypes.ClockOut, row.Was?.Shift.OutUtc, row.Out, setBreak);
            }
            return changed;
        }

        private static readonly string[] BreakPunches = PunchTypes.StoredVariants
            .Where(t => PunchTypes.Normalize(t) is PunchTypes.BreakStart or PunchTypes.BreakEnd).ToArray();

        /// <summary>The break the shift will have must be the one that was on screen when it was saved.</summary>
        private static bool BreakChanges(Edited row, ShiftEvent? clockOut)
        {
            // New times can make the rule give another break than the one typed.
            if (row.Now.BreakTyped == true && row.Now.BreakMinutes != null) return true;
            var was = row.Was == null ? null : BreakOf(row.Was);
            if (row.Now.BreakMinutes == null) return Data(clockOut?.EventObject).ContainsKey(BreakKey);
            if (row.Now.BreakMinutes != was) return true;
            // A break that was clocked no longer adds up the same once the shift around it moves.
            return !row.Was!.Shift.BreakAutoDeducted && was > 0 && (row.In != row.Was.Shift.InUtc || row.Out != row.Was.Shift.OutUtc);
        }

        private static int? BreakOf(AttributedShift s) => s.Shift.State == WorkedShiftState.Complete ? s.Shift.BreakMinutes : null;

        private const string BreakKey = "breakMinutes";
        private const string PhotoAtKey = "photoAt";

        /// <summary>Remembers the first time of a punch that has a photo, before a correction replaces it.</summary>
        private static string KeepPhotoTime(ShiftEvent punch)
        {
            var data = Data(punch.EventObject);
            if (!data.ContainsKey(PhotoAtKey))
                data[PhotoAtKey] = DateTime.SpecifyKind(punch.EventDate, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture);
            return data.ToJsonString();
        }

        private static JsonObject Data(string? eventObject)
        {
            try { return JsonNode.Parse(string.IsNullOrWhiteSpace(eventObject) ? "{}" : eventObject) as JsonObject ?? new JsonObject(); }
            catch (JsonException) { return new JsonObject(); }
        }

        /// <summary>A person has now set the time, so it is no longer an automatic clock-out.</summary>
        private static string Mark(string? eventObject, string type, bool withBreak, int? breakMinutes)
        {
            var data = Data(eventObject);
            foreach (var key in data.Select(p => p.Key).Where(k => k.Equals("autoClockOut", StringComparison.OrdinalIgnoreCase)).ToList()) data.Remove(key);
            data[type == PunchTypes.ClockIn ? "manualClockIn" : "manualClockOut"] = true;
            if (withBreak) data.Remove(BreakKey);
            if (withBreak && breakMinutes != null) data[BreakKey] = breakMinutes;
            return data.ToJsonString();
        }

        /// <summary>Without an open shift the person is not at work, and could not clock in again if we said so.</summary>
        private async Task RefreshStatusAsync(string companyId, int personId)
        {
            var status = await _context.Persons.Where(p => p.PersonId == personId).Select(p => p.StatusShiftWork).FirstOrDefaultAsync();
            if (status?.StartsWith("OnShift", StringComparison.OrdinalIgnoreCase) != true) return;

            var last = await _context.ShiftEvents.AsNoTracking()
                .Where(e => e.CompanyId == companyId && e.PersonId == personId && PunchTypes.StoredVariants.Contains(e.EventType) && !BreakPunches.Contains(e.EventType))
                .OrderByDescending(e => e.EventDate).Select(e => e.EventType).FirstOrDefaultAsync();
            if (PunchTypes.Normalize(last) != PunchTypes.ClockIn) await _people.UpdatePersonStatusShiftWork(personId, "OffShift");
        }

        private async Task<string> NameOfAsync(ActingPerson actor)
        {
            var name = actor.PersonId is { } id ? await _context.Persons.Where(p => p.PersonId == id).Select(p => p.Name).FirstOrDefaultAsync() : null;
            name ??= await _context.CompanyUsers.Where(u => u.CompanyUserId == actor.CompanyUserId).Select(u => u.DisplayName ?? u.Email).FirstOrDefaultAsync();
            return name is { Length: > 200 } ? name[..200] : name ?? string.Empty;
        }

        private async Task<Dictionary<int, Site>> LoadSitesAsync(string companyId)
        {
            var companyZone = await _companyZone.GetAsync(companyId);
            return (await _context.Locations.AsNoTracking().Where(l => l.CompanyId == companyId).Select(l => new { l.LocationId, l.Name, l.TimeZone }).ToListAsync())
                .ToDictionary(l => l.LocationId, l => new Site(l.Name, LineupTime.TryResolve(l.TimeZone, out var zone) ? zone : companyZone));
        }

        private static Func<int?, TimeZoneInfo> ZoneOf(Dictionary<int, Site> sites, TimeZoneInfo companyZone) =>
            id => id is { } key && sites.TryGetValue(key, out var site) ? site.Zone : companyZone;

        private static string? Wall(DateTime? utc, TimeZoneInfo zone) =>
            utc is { } at ? TimeZoneInfo.ConvertTimeFromUtc(at, zone).ToString(TimeFormat, CultureInfo.InvariantCulture) : null;

        private static bool TryTime(string? text, out TimeOnly? time)
        {
            time = null;
            if (string.IsNullOrWhiteSpace(text)) return true;
            if (!TimeOnly.TryParseExact(text, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)) return false;
            time = parsed;
            return true;
        }
    }
}
