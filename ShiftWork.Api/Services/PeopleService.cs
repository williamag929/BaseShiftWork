using Microsoft.Extensions.Logging;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace ShiftWork.Api.Services
{
    /// <summary>
    /// Defines the contract for the people service.
    /// </summary>
    public interface IPeopleService
    {
    Task<IEnumerable<Person>> GetAll(string companyId, int pageNumber, int pageSize, string searchQuery);
    Task<IEnumerable<Person>> GetAllFor(SiteScope scope, string companyId, int pageNumber, int pageSize, string searchQuery);
    Task<Person?> Get(string companyId, int personId);
    Task<Person> Add(Person person);
    /// <summary>"email" or "phone" when somebody of this company already has it, else null.</summary>
    Task<string?> FindDuplicateAsync(Person person);
    Task<Person> Update(Person person);
        Task<bool> Delete(string companyId, int personId);
    Task<Person?> UpdatePersonStatus(int personId, string status);
    Task<string?> GetPersonStatus(int personId);
    Task<Person?> UpdatePersonStatusShiftWork(int personId, string status);
    Task<string?> GetPersonStatusShiftWork(int personId);
    Task<IEnumerable<UnpublishedSchedulePersonDto>> GetPeopleWithUnpublishedSchedules(string companyId, DateTime? startDate, DateTime? endDate);
    }

    /// <summary>
    /// Service for managing people.
    /// </summary>
    public class PeopleService : IPeopleService
    {
        private readonly ShiftWorkContext _context;
        private readonly ILogger<PeopleService> _logger;
        private readonly IPlanEnforcementService _planEnforcement;

        /// <summary>
        /// Initializes a new instance of the <see cref="PeopleService"/> class.
        /// </summary>
        public PeopleService(ShiftWorkContext context, ILogger<PeopleService> logger, IPlanEnforcementService planEnforcement)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _planEnforcement = planEnforcement ?? throw new ArgumentNullException(nameof(planEnforcement));
        }

        public Task<IEnumerable<Person>> GetAll(string companyId, int pageNumber, int pageSize, string searchQuery) =>
            GetAllFor(SiteScope.Everything, companyId, pageNumber, pageSize, searchQuery);

        public async Task<IEnumerable<Person>> GetAllFor(SiteScope scope, string companyId, int pageNumber, int pageSize, string searchQuery)
        {
            var query = _context.Persons.Where(p => p.CompanyId == companyId);

            if (scope.Limited)
            {
                var seen = scope.People.ToList();
                query = query.Where(p => seen.Contains(p.PersonId));
            }

            if (!string.IsNullOrEmpty(searchQuery))
            {
                query = query.Where(p => p.Name.Contains(searchQuery));
            }

            return await query.OrderBy(p => p.PersonId).Skip((pageNumber - 1) * pageSize).Take(pageSize).ToListAsync();
        }

        public async Task<Person?> Get(string companyId, int personId)
        {
            return await _context.Persons.FirstOrDefaultAsync(p => p.CompanyId == companyId && p.PersonId == personId);
        }

        public async Task<Person> Add(Person person)
        {
            if (!person.IsSandbox && PlanEnforcementService.IsActiveStatus(person.Status))
                await _planEnforcement.EnsureCanActivateEmployeeAsync(person.CompanyId);

            return await _context.OneAtATimeAsync("people", person.CompanyId, async () =>
            {
                if (!person.IsSandbox) await EnsureEmailAsync(person.CompanyId, person.Email, person.PersonId);
                person.EmployeeNumber = CompanyRecords.EmployeeNumber(person.EmployeeNumber);
                await EnsureEmployeeNumberAsync(person.CompanyId, person.EmployeeNumber, person.PersonId);
                _context.Persons.Add(person);
                await _context.SaveChangesAsync();
                _logger.LogInformation("Person with ID {PersonId} created.", person.PersonId);
                return person;
            });
        }

        public async Task<string?> FindDuplicateAsync(Person person)
        {
            var email = (person.Email ?? string.Empty).Trim();
            if (email.Length > 0 && await WithEmailAsync(person.CompanyId, email, person.PersonId) != null) return "email";

            var phone = CompanyRecords.PhoneKey(person.PhoneNumber);
            if (phone.Length == 0) return null;
            // Compared here: phones are stored as typed, with spaces and signs.
            var phones = await _context.Persons
                .Where(p => p.CompanyId == person.CompanyId && !p.IsSandbox && p.PersonId != person.PersonId)
                .Select(p => p.PhoneNumber)
                .ToListAsync();
            return phones.Any(p => CompanyRecords.PhoneKey(p) == phone) ? "phone" : null;
        }

        private Task<Person?> WithEmailAsync(string companyId, string email, int except)
        {
            var wanted = email.ToLower();
            return _context.Persons.AsNoTracking()
                .Where(p => p.CompanyId == companyId && !p.IsSandbox && p.PersonId != except && p.Email.Trim().ToLower() == wanted)
                .OrderBy(p => p.Status == "Inactive").FirstOrDefaultAsync();
        }

        /// <summary>An email is one person in a company, however it is written in: new, edited or registered.</summary>
        private async Task EnsureEmailAsync(string companyId, string? email, int self)
        {
            var written = (email ?? string.Empty).Trim();
            if (written.Length == 0) return;
            if (!CompanyRecords.IsEmail(written)) throw new RecordRefusedException("person_email_invalid");
            if (await WithEmailAsync(companyId, written, self) is { } other)
                throw new RecordRefusedException("person_email_taken", conflict: true, inactive: other.Status == "Inactive", matchId: other.PersonId);
        }

        private async Task EnsureEmployeeNumberAsync(string companyId, string? number, int self)
        {
            if (number == null) return;
            var wanted = number.ToLower();
            var other = await _context.Persons.AsNoTracking()
                .Where(p => p.CompanyId == companyId && p.PersonId != self && p.EmployeeNumber != null && p.EmployeeNumber.ToLower() == wanted)
                .FirstOrDefaultAsync();
            if (other != null)
                throw new RecordRefusedException("person_employee_number_taken", conflict: true, inactive: other.Status == "Inactive", matchId: other.PersonId);
        }

        public Task<Person> Update(Person person) => _context.OneAtATimeAsync("people", person.CompanyId, () => SaveChangesToAsync(person));

        private async Task<Person> SaveChangesToAsync(Person person)
        {
            // Load existing entity to enable proper change tracking for audit
            var existingPerson = await _context.Persons
                .FirstOrDefaultAsync(p => p.PersonId == person.PersonId && p.CompanyId == person.CompanyId);

            if (existingPerson == null)
            {
                throw new InvalidOperationException($"Person with ID {person.PersonId} not found.");
            }

            // Compare against the persisted status: callers such as PATCH mutate the tracked instance before calling Update,
            // so existingPerson.Status may already carry the requested value.
            var persistedStatus = _context.Entry(existingPerson).OriginalValues[nameof(Person.Status)] as string;
            if (!existingPerson.IsSandbox
                && !PlanEnforcementService.IsActiveStatus(persistedStatus)
                && PlanEnforcementService.IsActiveStatus(person.Status))
                await _planEnforcement.EnsureCanActivateEmployeeAsync(existingPerson.CompanyId);
            if (IsInactive(person.Status) && !IsInactive(persistedStatus))
                await LastAdmin.KeepOneWithoutAsync(_context, existingPerson);

            // Only a changed email is looked at: people saved before this rule can still be edited.
            var persistedEmail = _context.Entry(existingPerson).OriginalValues[nameof(Person.Email)] as string;
            if (!existingPerson.IsSandbox && !string.Equals(persistedEmail?.Trim(), person.Email?.Trim(), StringComparison.OrdinalIgnoreCase))
                await EnsureEmailAsync(existingPerson.CompanyId, person.Email, existingPerson.PersonId);

            // Update properties individually so EF Core tracks which fields changed
            existingPerson.Name = person.Name;
            existingPerson.Email = person.Email;
            existingPerson.PhoneNumber = person.PhoneNumber;
            existingPerson.Address = person.Address;
            // The PIN is never sent to clients, so an empty one means "not changed".
            if (!string.IsNullOrEmpty(person.Pin)) existingPerson.Pin = person.Pin;
            existingPerson.City = person.City;
            existingPerson.State = person.State;
            existingPerson.Region = person.Region;
            existingPerson.Street = person.Street;
            existingPerson.Building = person.Building;
            existingPerson.Floor = person.Floor;
            existingPerson.Status = person.Status;
            existingPerson.StatusShiftWork = person.StatusShiftWork;
            existingPerson.PhotoUrl = person.PhotoUrl;
            existingPerson.ExternalCode = person.ExternalCode;
            // Apps that don't know the field send nothing, and must not clear it.
            if (person.EmployeeNumber != null)
            {
                var number = CompanyRecords.EmployeeNumber(person.EmployeeNumber);
                var before = _context.Entry(existingPerson).OriginalValues[nameof(Person.EmployeeNumber)] as string;
                if (!string.Equals(before, number, StringComparison.OrdinalIgnoreCase))
                    await EnsureEmployeeNumberAsync(existingPerson.CompanyId, number, existingPerson.PersonId);
                existingPerson.EmployeeNumber = number;
            }
            existingPerson.PreferredLanguage = person.PreferredLanguage;
            existingPerson.PhotoExempt = person.PhotoExempt;
            existingPerson.RoleId = person.RoleId;
            existingPerson.PtoAccrualRatePerMonth = person.PtoAccrualRatePerMonth;
            existingPerson.PtoStartingBalance = person.PtoStartingBalance;
            existingPerson.PtoStartDate = person.PtoStartDate;
            existingPerson.PtoLastAccruedAt = person.PtoLastAccruedAt;
            existingPerson.LastUpdatedAt = DateTime.UtcNow;
            existingPerson.LastUpdatedBy = person.LastUpdatedBy;

            await _context.SaveChangesAsync();
            _logger.LogInformation("Person with ID {PersonId} updated.", person.PersonId);
            return existingPerson;
        }

        public async Task<bool> Delete(string companyId, int personId)
        {
            var person = await _context.Persons.FirstOrDefaultAsync(p => p.CompanyId == companyId && p.PersonId == personId);
            if (person == null)
            {
                return false;
            }

            await LastAdmin.KeepOneWithoutAsync(_context, person);

            // To prevent referential integrity errors, we must first remove the records
            // from the join table (PersonCrews) before deleting the Person.
            var personCrews = _context.PersonCrews.Where(pc => pc.PersonId == personId);
            if (await personCrews.AnyAsync())
            {
                _context.PersonCrews.RemoveRange(personCrews);
            }

            // Also remove associated ScheduleShifts to prevent integrity errors
            var scheduleShifts = _context.ScheduleShifts.Where(ss => ss.PersonId == personId);
            if (await scheduleShifts.AnyAsync())
            {
                _context.ScheduleShifts.RemoveRange(scheduleShifts);
            }

            _context.Persons.Remove(person);
            await _context.SaveChangesAsync();
            _logger.LogInformation("Person with ID {PersonId} for company {CompanyId} deleted.", personId, companyId);
            return true;
        }

        public async Task<Person?> UpdatePersonStatus(int personId, string status)
        {
            var person = await _context.Persons.FindAsync(personId);
            if (person != null)
            {
                if (!person.IsSandbox
                    && !PlanEnforcementService.IsActiveStatus(person.Status)
                    && PlanEnforcementService.IsActiveStatus(status))
                    await _planEnforcement.EnsureCanActivateEmployeeAsync(person.CompanyId);
                if (IsInactive(status) && !IsInactive(person.Status))
                    await LastAdmin.KeepOneWithoutAsync(_context, person);

                person.Status = status;
                await _context.SaveChangesAsync();
                _logger.LogInformation("Status for person with ID {PersonId} updated to {Status}.", person.PersonId, status);
            }
            return person;
        }

        private static bool IsInactive(string? status) => string.Equals(status, "Inactive", StringComparison.OrdinalIgnoreCase);

        public async Task<string?> GetPersonStatus(int personId)
        {
            var person = await _context.Persons.FindAsync(personId);
            return person?.Status;
        }


    public async Task<Person?> UpdatePersonStatusShiftWork(int personId, string status)
        {
            var person = await _context.Persons.FindAsync(personId);
            if (person != null)
            {
                person.StatusShiftWork = status;
                await _context.SaveChangesAsync();
                _logger.LogInformation("Status for person with ID {PersonId} updated to {Status}.", person.PersonId, status);
            }
            return person;
        }

    public async Task<string?> GetPersonStatusShiftWork(int personId)
        {
            var person = await _context.Persons.FindAsync(personId);
            return person?.StatusShiftWork;
        }

        public async Task<IEnumerable<UnpublishedSchedulePersonDto>> GetPeopleWithUnpublishedSchedules(string companyId, DateTime? startDate, DateTime? endDate)
        {
            var schedulesQuery = _context.Schedules.Where(s => s.CompanyId == companyId);

            if (startDate.HasValue && endDate.HasValue)
            {
                var start = startDate.Value;
                var end = endDate.Value;
                schedulesQuery = schedulesQuery.Where(s => s.StartDate <= end && s.EndDate >= start);
            }
            else if (startDate.HasValue)
            {
                var start = startDate.Value;
                schedulesQuery = schedulesQuery.Where(s => s.StartDate >= start);
            }
            else if (endDate.HasValue)
            {
                var end = endDate.Value;
                schedulesQuery = schedulesQuery.Where(s => s.EndDate <= end);
            }

            schedulesQuery = schedulesQuery.Where(s => s.Status == null || s.Status.ToLower() != "published");

            var results = await schedulesQuery
                .Join(
                    _context.Persons.Where(p => p.CompanyId == companyId),
                    s => s.PersonId,
                    p => p.PersonId.ToString(),
                    (s, p) => new { Schedule = s, Person = p }
                )
                .GroupBy(x => new { x.Person.PersonId, x.Person.Name, x.Person.Email })
                .Select(g => new UnpublishedSchedulePersonDto
                {
                    PersonId = g.Key.PersonId,
                    Name = g.Key.Name,
                    Email = g.Key.Email,
                    UnpublishedScheduleCount = g.Count(),
                    ScheduleIds = g.Select(x => x.Schedule.ScheduleId).Distinct().ToList()
                })
                .OrderBy(x => x.Name)
                .ToListAsync();

            return results;
        }        
    }
}