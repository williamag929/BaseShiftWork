using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public interface IMyProfileService
    {
        Task<MyProfileDto?> GetAsync(string companyId, int personId);
        /// <exception cref="ArgumentException">The name was sent empty.</exception>
        Task<MyProfileDto?> UpdateAsync(string companyId, int personId, MyProfileChangesDto changes);
    }

    /// <summary>
    /// A person's own record. The e-mail is not changed here: it is how they sign in, so it belongs to the account.
    /// </summary>
    public class MyProfileService : IMyProfileService
    {
        private readonly ShiftWorkContext _context;

        public MyProfileService(ShiftWorkContext context) => _context = context;

        public async Task<MyProfileDto?> GetAsync(string companyId, int personId) =>
            await FindAsync(companyId, personId) is { } person ? Of(person) : null;

        public async Task<MyProfileDto?> UpdateAsync(string companyId, int personId, MyProfileChangesDto changes)
        {
            if (changes.Name != null && changes.Name.Trim().Length == 0) throw new ArgumentException("Say your name.");
            if (await FindAsync(companyId, personId) is not { } person) return null;

            if (changes.Name != null) person.Name = changes.Name.Trim();
            if (changes.PhoneNumber != null) person.PhoneNumber = changes.PhoneNumber.Trim() is { Length: > 0 } phone ? phone : null;
            if (changes.PreferredLanguage != null) person.PreferredLanguage = NotificationLocalizer.Normalize(changes.PreferredLanguage);
            person.LastUpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            return Of(person);
        }

        private Task<Person?> FindAsync(string companyId, int personId) =>
            _context.Persons.FirstOrDefaultAsync(p => p.CompanyId == companyId && p.PersonId == personId);

        private static MyProfileDto Of(Person p) => new(p.Name, p.Email, p.PhoneNumber, p.PreferredLanguage, p.PhotoUrl, p.EmployeeNumber);
    }
}
