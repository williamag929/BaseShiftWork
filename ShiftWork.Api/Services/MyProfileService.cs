using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public interface IMyProfileService
    {
        Task<MyProfileDto?> GetAsync(string companyId, int personId);
        /// <exception cref="ArgumentException">A value cannot be kept.</exception>
        /// <exception cref="NameLockedException">Another name was sent by somebody who may not rename.</exception>
        Task<MyProfileDto?> UpdateAsync(string companyId, int personId, MyProfileChangesDto changes, bool mayRename);
    }

    public class NameLockedException : Exception
    {
        public NameLockedException() : base("Ask your manager to correct your name.") { }
    }

    /// <summary>
    /// A person's own record. The e-mail is not changed here: it is how they sign in, so it belongs to the account.
    /// </summary>
    public class MyProfileService : IMyProfileService
    {
        private const int NameLength = 100, PhoneLength = 30;

        private readonly ShiftWorkContext _context;
        private readonly string _photoBucket;

        public MyProfileService(ShiftWorkContext context, IConfiguration? configuration = null)
        {
            _context = context;
            _photoBucket = configuration == null ? PhotoFile.DefaultBucket : PhotoFile.Bucket(configuration);
        }

        public async Task<MyProfileDto?> GetAsync(string companyId, int personId) =>
            await FindAsync(companyId, personId) is { } person ? Of(person) : null;

        public async Task<MyProfileDto?> UpdateAsync(string companyId, int personId, MyProfileChangesDto changes, bool mayRename)
        {
            var name = changes.Name?.Trim();
            var number = changes.PhoneNumber?.Trim();
            if (name is { Length: 0 }) throw new ArgumentException("Say your name.");
            if (number is { Length: > PhoneLength }) throw new ArgumentException($"Use {PhoneLength} characters or fewer for the phone number.");
            if (changes.PhotoUrl != null && !PhotoLinks.IsOurs(changes.PhotoUrl, _photoBucket)) throw new ArgumentException("Upload the photo from the app.");
            if (await FindAsync(companyId, personId) is not { } person) return null;

            // The name is the one on the company's payroll record. Phones already installed send it back unchanged.
            if (name != null && name != person.Name?.Trim())
            {
                if (!mayRename) throw new NameLockedException();
                if (name.Length > NameLength) throw new ArgumentException($"Use {NameLength} characters or fewer for the name.");
                person.Name = name;
            }
            if (number != null) person.PhoneNumber = number.Length > 0 ? number : null;
            if (changes.PhotoUrl != null) person.PhotoUrl = changes.PhotoUrl;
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
