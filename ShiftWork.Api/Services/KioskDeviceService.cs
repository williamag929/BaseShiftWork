using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace ShiftWork.Api.Services
{
    public class KioskDeviceService : IKioskDeviceService
    {
        public static readonly TimeSpan CodeLifetime = TimeSpan.FromHours(1);
        private static readonly TimeSpan SeenEvery = TimeSpan.FromMinutes(5);
        // No 0/O, 1/I/L: the code is read on one screen and typed on another.
        private const string CodeAlphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";
        private const int CodeLength = 8;

        private readonly ShiftWorkContext _context;
        private readonly Func<DateTime> _now;

        public KioskDeviceService(ShiftWorkContext context, Func<DateTime>? now = null)
        {
            _context = context;
            _now = now ?? (() => DateTime.UtcNow);
        }

        public async Task<KioskDeviceCodeDto> CreateAsync(string companyId, string name)
        {
            var code = RandomNumberGenerator.GetString(CodeAlphabet, CodeLength);
            var now = _now();
            var device = new KioskDevice
            {
                CompanyId = companyId,
                Name = name.Trim(),
                CodeHash = Hash(code),
                CodeExpiresAt = now + CodeLifetime,
                CreatedAt = now,
            };
            _context.KioskDevices.Add(device);
            await _context.SaveChangesAsync();

            return new KioskDeviceCodeDto
            {
                KioskDeviceId = device.KioskDeviceId,
                Code = $"{code[..4]}-{code[4..]}",
                ExpiresAt = device.CodeExpiresAt.Value,
            };
        }

        public async Task<KioskActivationResult> ActivateAsync(string code, string? expectedCompanyId)
        {
            var typed = new string((code ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
            var hash = Hash(typed);
            var now = _now();
            var device = await _context.KioskDevices.FirstOrDefaultAsync(d => d.CodeHash == hash);
            if (device == null || device.RevokedAt != null || device.CodeExpiresAt < now)
                return new KioskActivationResult(KioskActivationStatus.InvalidCode);
            if (!string.IsNullOrEmpty(expectedCompanyId) && !SameCompany(expectedCompanyId, device.CompanyId))
                return new KioskActivationResult(KioskActivationStatus.OtherCompany);

            var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            device.KeyHash = Hash(key);
            device.CodeHash = null;
            device.CodeExpiresAt = null;
            device.ActivatedAt = now;
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                return new KioskActivationResult(KioskActivationStatus.InvalidCode);
            }

            return new KioskActivationResult(KioskActivationStatus.Ok,
                new KioskActivationDto { DeviceKey = key, CompanyId = device.CompanyId, Name = device.Name });
        }

        public async Task<List<KioskDeviceDto>> ListAsync(string companyId)
        {
            var now = _now();
            var devices = await _context.KioskDevices.AsNoTracking()
                .Where(d => d.CompanyId == companyId)
                .OrderBy(d => d.RevokedAt != null).ThenBy(d => d.Name)
                .ToListAsync();
            var sites = await _context.Locations.AsNoTracking()
                .Where(l => l.CompanyId == companyId)
                .ToDictionaryAsync(l => l.LocationId, l => l.Name);

            return devices.Select(d => new KioskDeviceDto
            {
                KioskDeviceId = d.KioskDeviceId,
                Name = d.Name,
                Status = d.RevokedAt != null ? "off" : d.ActivatedAt != null ? "active" : d.CodeExpiresAt < now ? "expired" : "pending",
                CreatedAt = d.CreatedAt,
                ActivatedAt = d.ActivatedAt,
                LastSeenAt = d.LastSeenAt,
                LocationName = d.LastLocationId is { } site && sites.TryGetValue(site, out var siteName) ? siteName : null,
            }).ToList();
        }

        public async Task<bool> RevokeAsync(string companyId, int kioskDeviceId)
        {
            var device = await _context.KioskDevices
                .FirstOrDefaultAsync(d => d.KioskDeviceId == kioskDeviceId && d.CompanyId == companyId);
            if (device == null) return false;

            device.RevokedAt ??= _now();
            device.CodeHash = null;
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                // The tablet used its code meanwhile: switch off what it just became.
                await _context.Entry(device).ReloadAsync();
                device.RevokedAt ??= _now();
                device.CodeHash = null;
                await _context.SaveChangesAsync();
            }
            return true;
        }

        public Task<bool> GetRequireKeyAsync(string companyId) =>
            _context.CompanySettings.AnyAsync(s => s.CompanyId == companyId && s.KioskRequireDeviceKey);

        public async Task SetRequireKeyAsync(string companyId, bool required)
        {
            var settings = await _context.CompanySettings.FirstOrDefaultAsync(s => s.CompanyId == companyId);
            if (settings == null)
            {
                var zone = await _context.Companies.Where(c => c.CompanyId == companyId).Select(c => c.TimeZone).FirstOrDefaultAsync();
                settings = new CompanySettings
                {
                    CompanyId = companyId,
                    DefaultTimeZone = string.IsNullOrWhiteSpace(zone) ? "UTC" : zone,
                    LastUpdatedAt = _now(),
                    LastUpdatedBy = "System",
                };
                _context.CompanySettings.Add(settings);
            }
            settings.KioskRequireDeviceKey = required;
            await _context.SaveChangesAsync();
        }

        public async Task<KioskAccess> CheckAsync(string companyId, string? key, ClaimsPrincipal user, int? locationId = null)
        {
            if (!string.IsNullOrEmpty(key))
            {
                var hash = Hash(key);
                var device = await _context.KioskDevices.FirstOrDefaultAsync(d => d.KeyHash == hash);
                if (device == null || device.RevokedAt != null || !SameCompany(device.CompanyId, companyId))
                    return KioskAccess.KeyRefused;
                await SeenAsync(device, locationId);
                return KioskAccess.Allowed;
            }

            if (await IsMemberAsync(user, companyId)) return KioskAccess.Allowed;
            return await GetRequireKeyAsync(companyId) ? KioskAccess.ActivationRequired : KioskAccess.Allowed;
        }

        public Task<int?> IdOfKeyAsync(string key)
        {
            var hash = Hash(key);
            return _context.KioskDevices.Where(d => d.KeyHash == hash).Select(d => (int?)d.KioskDeviceId).FirstOrDefaultAsync();
        }

        private async Task SeenAsync(KioskDevice device, int? locationId)
        {
            var now = _now();
            if (locationId is { } site && site != device.LastLocationId &&
                await _context.Locations.AnyAsync(l => l.LocationId == site && l.CompanyId == device.CompanyId))
                device.LastLocationId = site;
            else if (device.LastSeenAt is { } seen && now - seen < SeenEvery)
                return;

            device.LastSeenAt = now;
            await _context.SaveChangesAsync();
        }

        public async Task<bool> AnswersBelongToCallerAsync(IReadOnlyCollection<KioskAnswer> answers, ClaimsPrincipal user)
        {
            var punchIds = answers.Select(a => a.ShiftEventId).Distinct().ToList();
            var punches = await _context.ShiftEvents.AsNoTracking()
                .Where(e => punchIds.Contains(e.EventLogId))
                .Select(e => new { e.EventLogId, e.CompanyId, e.PersonId })
                .ToDictionaryAsync(e => e.EventLogId);
            if (punches.Count != punchIds.Count) return false;

            foreach (var group in punches.Values.GroupBy(p => p.CompanyId))
            {
                if (!await IsMemberAsync(user, group.Key)) return false;
                var (personId, isManager) = await CallerAsync(user, group.Key);
                if (!isManager && group.Any(p => p.PersonId != personId)) return false;
            }

            var questionIds = answers.Select(a => a.KioskQuestionId).Distinct().ToList();
            var questions = await _context.KioskQuestions.AsNoTracking()
                .Where(q => questionIds.Contains(q.KioskQuestionId))
                .Select(q => new { q.KioskQuestionId, q.CompanyId })
                .ToDictionaryAsync(q => q.KioskQuestionId, q => q.CompanyId.ToString());

            return answers.All(a => questions.TryGetValue(a.KioskQuestionId, out var owner) && owner == punches[a.ShiftEventId].CompanyId);
        }

        /// <summary>Who the caller is inside a company, and whether they may touch other people's punches.</summary>
        private async Task<(int? PersonId, bool IsManager)> CallerAsync(ClaimsPrincipal user, string companyId)
        {
            int? personId;
            string? companyUserId;
            if (UserClaims.AccountId(user) is { } accountId)
            {
                personId = await _context.Persons.Where(p => p.CompanyId == companyId && p.AccountId == accountId)
                    .Select(p => (int?)p.PersonId).FirstOrDefaultAsync();
                companyUserId = await _context.CompanyUsers.Where(u => u.CompanyId == companyId && u.AccountId == accountId)
                    .Select(u => u.CompanyUserId).FirstOrDefaultAsync();
            }
            else
            {
                (personId, companyUserId) = await new ActingPersonService(_context).ResolveAsync(user, companyId);
            }

            var isManager = companyUserId != null && await _context.UserRoles
                .Where(r => r.CompanyUserId == companyUserId && r.CompanyId == companyId && r.CompanyUser.IsActive)
                .AnyAsync(r => _context.RolePermissions.Any(p => p.RoleId == r.RoleId && p.Permission.Key == "shift-events.update"));
            return (personId, isManager);
        }

        public Task<string?> CompanyOfPersonAsync(int personId) =>
            _context.Persons.Where(p => p.PersonId == personId).Select(p => (string?)p.CompanyId).FirstOrDefaultAsync();

        /// <summary>A signed-in person of this company, who needs no tablet key.</summary>
        private async Task<bool> IsMemberAsync(ClaimsPrincipal user, string companyId)
        {
            if (user.Identity?.IsAuthenticated != true) return false;
            if (UserClaims.IsApiSession(user)) return user.FindFirstValue("companyId") == companyId;

            if (UserClaims.AccountId(user) is { } accountId)
                return await _context.CompanyUsers.AnyAsync(u => u.CompanyId == companyId && u.AccountId == accountId && u.IsActive)
                    || await _context.Persons.AnyAsync(p => p.CompanyId == companyId && p.AccountId == accountId && p.Status != "Inactive");

            var uid = UserClaims.GetUserId(user);
            var email = UserClaims.EmailFor(user, companyId);
            return await _context.CompanyUsers.AnyAsync(u => u.CompanyId == companyId && u.IsActive && (u.Uid == uid || (email != null && u.Email == email)))
                || (email != null && await _context.Persons.AnyAsync(p => p.CompanyId == companyId && p.Email == email && p.Status != "Inactive"));
        }

        private static bool SameCompany(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    }
}
