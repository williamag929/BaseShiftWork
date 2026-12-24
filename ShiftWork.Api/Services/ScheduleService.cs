using Microsoft.Extensions.Logging;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ShiftWork.Api.Services
{
    /// <summary>
    /// Defines the contract for the schedule service.
    /// </summary>
    public interface IScheduleService
    {
        Task<IEnumerable<Schedule>> GetAll(string companyId);
        Task<Schedule> Get(string companyId, int scheduleId);
        Task<IEnumerable<Schedule>> GetSchedules(string companyId, int? personId, int? locationId, DateTime? startDate, DateTime? endDate, string searchQuery);
        Task<(IEnumerable<Schedule> Items, int TotalCount)> GetSchedulesPaged(string companyId, int? personId, int? locationId, DateTime? startDate, DateTime? endDate, string searchQuery, int page, int pageSize, bool includeVoided = false);
        /// <summary>The same page, of what a site-limited member may read.</summary>
        Task<(IEnumerable<Schedule> Items, int TotalCount)> GetSchedulesPagedFor(SiteScope scope, string companyId, int? personId, int? locationId, DateTime? startDate, DateTime? endDate, string searchQuery, int page, int pageSize, bool includeVoided);
        Task<Schedule> Add(Schedule schedule, bool tell = true);
        Task<Schedule> Update(Schedule schedule, bool tell = true);
        Task<bool> Delete(string companyId, int scheduleId, bool tell = true);
        Task<List<ScheduleShift>> PartsOf(string companyId, int scheduleId);
        Task<Schedule> VoidSchedule(string companyId, int scheduleId, string voidedBy, bool tell = true);
    }

    /// <summary>The saved shift is no longer the one the caller read.</summary>
    public sealed class ShiftMovedException : Exception
    {
    }

    /// <summary>
    /// Service for managing schedules.
    /// </summary>
    public class ScheduleService : IScheduleService
    {
        private readonly ShiftWorkContext _context;
        private readonly ILogger<ScheduleService> _logger;
        private readonly ShiftNotices _notices;

        /// <summary>
        /// Initializes a new instance of the <see cref="ScheduleService"/> class.
        /// </summary>
        public ScheduleService(ShiftWorkContext context, ILogger<ScheduleService> logger, ShiftNotices notices)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _notices = notices ?? throw new ArgumentNullException(nameof(notices));
        }

        public async Task<IEnumerable<Schedule>> GetAll(string companyId)
        {
            return await _context.Schedules.Where(s => s.CompanyId == companyId && s.Status != "void").OrderBy(s => s.ScheduleId).ToListAsync();
        }

        public async Task<Schedule> Get(string companyId, int scheduleId)
        {
            return await _context.Schedules.FirstOrDefaultAsync(s => s.CompanyId == companyId && s.ScheduleId == scheduleId);
        }

        public async Task<IEnumerable<Schedule>> GetSchedules(string companyId, int? personId, int? locationId, DateTime? startDate, DateTime? endDate, string searchQuery)
        {
            var query = _context.Schedules
                .Include(s => s.Location)
                .Include(s => s.Area)
                .Where(s => s.CompanyId == companyId && s.Status != "void");

            if (personId.HasValue)
            {
                query = query.Where(s => s.PersonId == personId.ToString());
            }

            if (locationId.HasValue)
            {
                query = query.Where(s => s.LocationId == locationId.Value);
            }

            if (startDate.HasValue)
            {
                query = query.Where(s => s.StartDate >= startDate.Value);
            }

            if (endDate.HasValue)
            {
                query = query.Where(s => s.EndDate <= endDate.Value);
            }

            if (!string.IsNullOrEmpty(searchQuery))
            {
                query = query.Where(s => s.Name.Contains(searchQuery) || s.Description.Contains(searchQuery));
            }

            var result = await query.OrderBy(s => s.ScheduleId).ToListAsync();
            return (IEnumerable<Schedule>)result;
        }

        public Task<(IEnumerable<Schedule> Items, int TotalCount)> GetSchedulesPaged(string companyId, int? personId, int? locationId, DateTime? startDate, DateTime? endDate, string searchQuery, int page, int pageSize, bool includeVoided = false) =>
            GetSchedulesPagedFor(SiteScope.Everything, companyId, personId, locationId, startDate, endDate, searchQuery, page, pageSize, includeVoided);

        public async Task<(IEnumerable<Schedule> Items, int TotalCount)> GetSchedulesPagedFor(SiteScope scope, string companyId, int? personId, int? locationId, DateTime? startDate, DateTime? endDate, string searchQuery, int page, int pageSize, bool includeVoided)
        {
            var query = _context.Schedules
                .Include(s => s.Location)
                .Include(s => s.Area)
                .Where(s => s.CompanyId == companyId);

            if (scope.Limited)
            {
                var own = scope.PersonId?.ToString() ?? string.Empty;
                var sites = scope.Sites.ToList();
                query = query.Where(s => s.PersonId == own || (s.LocationId != null && sites.Contains(s.LocationId.Value)));
            }

            if (!includeVoided)
            {
                query = query.Where(s => s.Status != "void");
            }

            if (personId.HasValue)
            {
                query = query.Where(s => s.PersonId == personId.ToString());
            }

            if (locationId.HasValue)
            {
                query = query.Where(s => s.LocationId == locationId.Value);
            }

            if (startDate.HasValue)
            {
                query = query.Where(s => s.StartDate >= startDate.Value);
            }

            if (endDate.HasValue)
            {
                query = query.Where(s => s.EndDate <= endDate.Value);
            }

            if (!string.IsNullOrEmpty(searchQuery))
            {
                query = query.Where(s => s.Name.Contains(searchQuery) || s.Description.Contains(searchQuery));
            }

            var totalCount = await query.CountAsync();
            var items = await query
                .OrderBy(s => s.StartDate).ThenBy(s => s.ScheduleId)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, totalCount);
        }

        public async Task<Schedule> Add(Schedule schedule, bool tell = true)
        {
            _context.Schedules.Add(schedule);
            await _context.SaveChangesAsync();
            Notice(schedule, null, ShiftSnapshot.Of(schedule), tell);
            _logger.LogInformation("Schedule with ID {ScheduleId} created.", schedule.ScheduleId);
            return schedule;
        }

        // Copies onto the tracked row: callers load the schedule first (status, validation), and
        // attaching a second instance with the same key makes EF throw an identity conflict.
        public async Task<Schedule> Update(Schedule schedule, bool tell = true)
        {
            var existing = await _context.Schedules.FindAsync(schedule.ScheduleId);
            if (existing == null)
            {
                return null;
            }

            await using var held = await HoldAsync(existing);
            var before = ShiftSnapshot.Of(existing);
            var previous = existing.PersonId;
            _context.Entry(existing).CurrentValues.SetValues(schedule);
            if (existing.PersonId != previous) await HandOverAsync(existing, previous);
            await _context.SaveChangesAsync();
            if (held != null) await held.CommitAsync();
            Notice(existing, before, ShiftSnapshot.Of(existing), tell);
            _logger.LogInformation("Schedule with ID {ScheduleId} updated.", schedule.ScheduleId);
            return existing;
        }

        public Task<List<ScheduleShift>> PartsOf(string companyId, int scheduleId) =>
            _context.ScheduleShifts.AsNoTracking().Where(s => s.CompanyId == companyId && s.ScheduleId == scheduleId).ToListAsync();

        public async Task<bool> Delete(string companyId, int scheduleId, bool tell = true)
        {
            var schedule = await Get(companyId, scheduleId);
            if (schedule == null)
            {
                return false;
            }

            await using var held = await HoldAsync(schedule);
            _context.Schedules.Remove(schedule);
            await _context.SaveChangesAsync();
            if (held != null) await held.CommitAsync();
            Notice(schedule, ShiftSnapshot.Of(schedule), null, tell);
            _logger.LogInformation("Schedule with ID {ScheduleId} deleted.", scheduleId);
            return true;
        }

        public async Task<Schedule> VoidSchedule(string companyId, int scheduleId, string voidedBy, bool tell = true)
        {
            var schedule = await Get(companyId, scheduleId);
            if (schedule == null)
            {
                return null;
            }

            await using var held = await HoldAsync(schedule);
            var before = ShiftSnapshot.Of(schedule);
            schedule.Status = "void";
            schedule.VoidedBy = voidedBy;
            schedule.VoidedAt = DateTime.UtcNow;
            schedule.UpdatedAt = DateTime.UtcNow;
            schedule.UpdatedBy = voidedBy;

            await _context.SaveChangesAsync();
            if (held != null) await held.CommitAsync();
            Notice(schedule, before, null, tell);
            _logger.LogInformation("Schedule with ID {ScheduleId} voided by {VoidedBy}.", scheduleId, voidedBy);
            return schedule;
        }

        /// <summary>
        /// Holds the row, as taking a shift does, and reads it again: what was checked and who is told come from what the
        /// caller read, so a shift that moved since is refused rather than written over.
        /// </summary>
        private async Task<IDbContextTransaction?> HoldAsync(Schedule read)
        {
            var (person, start, end, site, status) = (read.PersonId, read.StartDate, read.EndDate, read.LocationId, read.Status);
            IDbContextTransaction? transaction = null;
            if (_context.Database.IsNpgsql())
            {
                if (_context.Database.CurrentTransaction == null) transaction = await _context.Database.BeginTransactionAsync();
                await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Schedules\" WHERE \"ScheduleId\" = {read.ScheduleId} AND \"CompanyId\" = {read.CompanyId} FOR UPDATE");
            }
            var entry = _context.Entry(read);
            await entry.ReloadAsync();
            if (entry.State != EntityState.Detached
                && (read.PersonId, read.StartDate, read.EndDate, read.LocationId, read.Status) == (person, start, end, site, status))
                return transaction;

            if (transaction != null) await transaction.DisposeAsync();
            throw new ShiftMovedException();
        }

        private void Notice(Schedule shift, ShiftSnapshot? before, ShiftSnapshot? after, bool tell)
        {
            var key = $"schedule:{shift.ScheduleId}";
            if (tell) _notices.Track(shift.CompanyId, key, before, after);
            else _notices.Amend(shift.CompanyId, key, after);
        }

        /// <summary>The parts of the shift go with it, and nobody is still asked to replace the one who had it.</summary>
        private async Task HandOverAsync(Schedule shift, string previous)
        {
            if (int.TryParse(previous, out var from) && int.TryParse(shift.PersonId, out var to))
            {
                var parts = await _context.ScheduleShifts
                    .Where(s => s.CompanyId == shift.CompanyId && s.ScheduleId == shift.ScheduleId && s.PersonId == from).ToListAsync();
                foreach (var part in parts) part.PersonId = to;
            }

            var requests = await _context.ReplacementRequests
                .Where(r => r.CompanyId == shift.CompanyId && r.ShiftId == shift.ScheduleId && r.Status == "Open").ToListAsync();
            foreach (var request in requests) request.Status = "Cancelled";
        }
    }
}
