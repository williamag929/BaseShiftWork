using Microsoft.Extensions.Logging;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services.Accounts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace ShiftWork.Api.Services
{
    public class CompanyUserService : ICompanyUserService
    {
        private readonly ShiftWorkContext _context;

        private readonly IAccountSessionService? _sessions;

        public CompanyUserService(ShiftWorkContext context, IAccountSessionService? sessions = null)
        {
            _context = context;
            _sessions = sessions;
        }

        public async Task<IEnumerable<CompanyUser>> GetAllByCompanyIdAsync(string companyId)
        {
            return await _context.CompanyUsers.
                Where(user => user.CompanyId == companyId)
                .OrderBy(user => user.CompanyUserId)
                .ToListAsync();
        }

        public async Task<CompanyUser> GetByUidAsync(string uid)
        {
            return await _context.CompanyUsers.FindAsync(uid);
        }

        public async Task<CompanyUser> GetByCompanyUserIdAsync(string companyUserId)
        {
            return await _context.CompanyUsers
                .FirstOrDefaultAsync(cu => cu.CompanyUserId == companyUserId);
        }

        public async Task<CompanyUser> CreateAsync(CompanyUser companyUser)
        {
            if (companyUser == null)
            {
                throw new ArgumentNullException(nameof(companyUser));
            }

            companyUser.CreatedAt = DateTime.UtcNow;  // Ensure CreatedAt is set on creation
            companyUser.UpdatedAt = DateTime.UtcNow;

            _context.CompanyUsers.Add(companyUser);
            await _context.SaveChangesAsync();
            return companyUser;
        }

        public async Task<CompanyUser> UpdateAsync(string uid, CompanyUser companyUser)
        {
            if (companyUser == null)
            {
                throw new ArgumentNullException(nameof(companyUser));
            }

            if (uid != companyUser.Uid)
            {
                throw new ArgumentException("UID in route must match UID in body.", nameof(uid));
            }

            var existingUser = await _context.CompanyUsers.FindAsync(companyUser.Uid);
            if (existingUser == null)
            {
                return null; // Or throw an exception, depending on your error handling strategy
            }

            // Update properties, except the primary key (Uid) and CompanyId (if it shouldn't be changed)
            existingUser.Email = companyUser.Email;
            existingUser.DisplayName = companyUser.DisplayName;
            existingUser.PhotoURL = companyUser.PhotoURL;
            existingUser.EmailVerified = companyUser.EmailVerified;
            existingUser.UpdatedAt = DateTime.UtcNow;

            _context.Entry(existingUser).State = EntityState.Modified; // Explicitly mark as modified
            await _context.SaveChangesAsync();
            return existingUser;
        }

        public async Task<bool> DeleteAsync(string uid)
        {
            var companyUser = await _context.CompanyUsers.FindAsync(uid);
            if (companyUser == null) return false;

            await LastAdmin.KeepOneAsync(_context, companyUser.CompanyId, u => u.CompanyUserId == companyUser.CompanyUserId);
            // The database does not cascade to the roles, so they go in the same save.
            _context.UserRoles.RemoveRange(await _context.UserRoles.Where(r => r.CompanyUserId == companyUser.CompanyUserId).ToListAsync());
            _context.CompanyUsers.Remove(companyUser);
            await _context.SaveChangesAsync();
            return true;
        }

        public async Task<CompanyUser> SetActiveAsync(string companyUserId, bool isActive)
        {
            var companyUser = await _context.CompanyUsers
                .FirstOrDefaultAsync(cu => cu.CompanyUserId == companyUserId);
            if (companyUser == null) return null;

            if (!isActive)
                await LastAdmin.KeepOneAsync(_context, companyUser.CompanyId, u => u.CompanyUserId == companyUserId);
            companyUser.IsActive = isActive;
            companyUser.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            // Blocked in this company is refused on every request. With no company left, sign them out too.
            if (!isActive && _sessions != null && companyUser.AccountId is { } accountId &&
                !await _context.CompanyUsers.AnyAsync(cu => cu.AccountId == accountId && cu.IsActive))
                await _sessions.EndAllAsync(accountId, "blocked");
            return companyUser;
        }
    }
}