using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public record ApprovalResult(int StatusCode, string? Error, string? Code = null)
    {
        public bool Ok => StatusCode == 200;
    }

    public interface IShiftSummaryApprovalService
    {
        Task<ApprovalResult> SetAsync(string companyId, UpdateShiftSummaryApprovalRequest request, ActingPerson actor);
    }

    /// <summary>Decides one person's day. The decision covers every site that person worked that day.</summary>
    public class ShiftSummaryApprovalService : IShiftSummaryApprovalService
    {
        public const string Approved = "approved";
        private static readonly HashSet<string> Statuses = new() { "not_shifted", "shifted", Approved, "avoid" };

        private readonly ShiftWorkContext _context;
        private readonly IWorkedTimeService _workedTime;
        private readonly TimeProvider _time;
        private readonly IOwnHoursService _own;

        public ShiftSummaryApprovalService(ShiftWorkContext context, IWorkedTimeService workedTime, TimeProvider time, IOwnHoursService own)
        {
            _own = own;
            _context = context;
            _workedTime = workedTime;
            _time = time;
        }

        public async Task<ApprovalResult> SetAsync(string companyId, UpdateShiftSummaryApprovalRequest request, ActingPerson actor)
        {
            if (!Statuses.Contains(request.Status))
                return new ApprovalResult(400, $"Unknown status. Use one of: {string.Join(", ", Statuses)}.");
            if (!await _context.Persons.AnyAsync(p => p.PersonId == request.PersonId && p.CompanyId == companyId))
                return new ApprovalResult(404, "Person not found.");

            int? minutes = null;
            string? fingerprint = null;
            var approver = actor.PersonId;
            if ((await _own.ForAsync(companyId, actor)).Approval(request.PersonId) == OwnHours.Another)
                return new ApprovalResult(403, "Someone else has to approve your own hours.", "own_hours");
            if (request.Status == Approved)
            {
                var own = (await _own.ForAsync(companyId, actor)).Approval(request.PersonId);
                if (own == OwnHours.Another)
                    return new ApprovalResult(403, "Someone else has to approve your own hours.", "own_hours");
                // The record says it was the same person, whichever of their logins was used.
                if (own == OwnHours.Self) approver = request.PersonId;

                var day = DateOnly.FromDateTime(request.Day);
                var shifts = await _workedTime.GetAsync(companyId, day, day, request.PersonId);
                if (shifts.Count == 0 || HasUnfinished(shifts))
                    return new ApprovalResult(409, "Finish the clock-in and clock-out first.");
                minutes = TotalMinutes(shifts);
                fingerprint = Fingerprint(shifts);
            }

            var date = request.Day.Date;
            var row = await _context.ShiftSummaryApprovals
                .FirstOrDefaultAsync(a => a.CompanyId == companyId && a.PersonId == request.PersonId && a.Day == date);
            if (row == null)
            {
                row = new ShiftSummaryApproval { CompanyId = companyId, PersonId = request.PersonId, Day = date };
                _context.ShiftSummaryApprovals.Add(row);
            }

            row.Status = request.Status;
            row.ApprovedBy = approver;
            row.ApprovedByCompanyUserId = actor.CompanyUserId;
            row.ApprovedAt = request.Status == Approved ? _time.GetUtcNow().UtcDateTime : null;
            row.ApprovedMinutes = minutes;
            row.ApprovedFingerprint = fingerprint;
            row.Notes = request.Notes;

            await _context.SaveChangesAsync();
            return new ApprovalResult(200, null);
        }

        internal static bool HasUnfinished(IEnumerable<AttributedShift> day) => day.Any(s => s.Shift.State != WorkedShiftState.Complete);

        internal static int TotalMinutes(IEnumerable<AttributedShift> day) => day.Sum(s => s.Shift.WorkedMinutes);

        public static string Fingerprint(IEnumerable<AttributedShift> day)
        {
            var text = string.Join(";", day.OrderBy(s => s.Shift.InUtc ?? s.Shift.OutUtc)
                .Select(s => $"{s.Shift.InUtc?.Ticks}|{s.Shift.OutUtc?.Ticks}|{s.Shift.WorkedMinutes}|{s.LocationId}"));
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        }

        public static bool Matches(ShiftSummaryApproval approval, IReadOnlyCollection<AttributedShift> day) => approval.ApprovedFingerprint != null
            ? approval.ApprovedFingerprint == Fingerprint(day)
            : approval.ApprovedMinutes == null || approval.ApprovedMinutes == TotalMinutes(day);
    }
}
