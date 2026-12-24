using Microsoft.Extensions.Logging;
using ShiftWork.Api.Data;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace ShiftWork.Api.Services
{
    /// <summary>
    /// Defines the contract for the company service.
    /// </summary>
    public interface ICompanyService
    {
        Task<IEnumerable<Company>> GetCompaniesByUidAsync(string uid, string? email = null);
        Task<IEnumerable<Company>> GetCompaniesByAccountAsync(Guid accountId);
        Task<Company> GetCompanyByIdAsync(string id);
        Task CreateCompanyAsync(Company company);
        Task<bool> UpdateCompanyAsync(Company company);
        Task<bool> DeleteCompanyAsync(string id);
    }

    /// <summary>
    /// Service for managing companies.
    /// </summary>
    public class CompanyService : ICompanyService
    {
        private readonly ShiftWorkContext _context;
        private readonly ILogger<CompanyService> _logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="CompanyService"/> class.
        /// </summary>
        public CompanyService(ShiftWorkContext context, ILogger<CompanyService> logger)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<IEnumerable<Company>> GetCompaniesByUidAsync(string uid, string? email = null)
        {
            // Match by Uid (Firebase UID or api_{guid})
            var byUid = await _context.CompanyUsers
                .Where(cu => cu.Uid == uid && cu.IsActive)
                .Select(cu => cu.Company)
                .Distinct()
                .ToListAsync();

            // Also match by email so users who belong to multiple companies
            // (e.g. self-registered + invited) see all of them regardless of UID type.
            if (!string.IsNullOrWhiteSpace(email))
            {
                var byEmail = await _context.CompanyUsers
                    .Where(cu => cu.Email.ToLower() == email.ToLower() && cu.IsActive)
                    .Select(cu => cu.Company)
                    .Distinct()
                    .ToListAsync();

                // Merge both sets, deduplicate by CompanyId
                var existingIds = new HashSet<string>(byUid.Select(c => c.CompanyId));
                foreach (var company in byEmail)
                {
                    if (existingIds.Add(company.CompanyId))
                        byUid.Add(company);
                }
            }

            return byUid;
        }

        public async Task<IEnumerable<Company>> GetCompaniesByAccountAsync(Guid accountId) =>
            await _context.Companies
                .Where(c => (_context.CompanyUsers.Any(u => u.CompanyId == c.CompanyId && u.AccountId == accountId) ||
                             _context.Persons.Any(p => p.CompanyId == c.CompanyId && p.AccountId == accountId)) &&
                            !_context.CompanyUsers.Any(u => u.CompanyId == c.CompanyId && u.AccountId == accountId && !u.IsActive) &&
                            !_context.Persons.Any(p => p.CompanyId == c.CompanyId && p.AccountId == accountId && p.Status == "Inactive"))
                .ToListAsync();

        public async Task<Company> GetCompanyByIdAsync(string id)
        {
            return await _context.Companies.FindAsync(id);
        }

        public async Task CreateCompanyAsync(Company company)
        {
            // Billing state is server-owned: every new company starts on the free trial, whatever the client sent.
            company.StripeCustomerId = null;
            company.StripeSubscriptionId = null;
            company.SubscriptionStatus = null;
            company.CurrentPeriodEnd = null;
            PlanCatalog.StartTrial(company, DateTime.UtcNow);
            _context.Companies.Add(company);
            _context.CompanySettings.Add(CompanySettingsService.ForNewCompany(company.CompanyId, company.TimeZone));
            _context.BreakRuleVersions.Add(BreakRuleVersion.ForNewCompany(company.CompanyId));
            await _context.SaveChangesAsync();
            _logger.LogInformation("Company with ID {CompanyId} created.", company.CompanyId);
        }

        public async Task<bool> UpdateCompanyAsync(Company company)
        {
            var entry = _context.Entry(company);
            entry.State = EntityState.Modified;
            // Billing state is written only by the Stripe webhook; a settings-page save must never touch it.
            foreach (var name in new[] { nameof(Company.Plan), nameof(Company.StripeCustomerId), nameof(Company.StripeSubscriptionId),
                         nameof(Company.SubscriptionStatus), nameof(Company.CurrentPeriodEnd), nameof(Company.TrialEndsAt) })
                entry.Property(name).IsModified = false;
            try
            {
                await _context.SaveChangesAsync();
                _logger.LogInformation("Company with ID {CompanyId} updated.", company.CompanyId);
                return true;
            }
            catch (DbUpdateConcurrencyException)
            {
                if (!await CompanyExists(company.CompanyId))
                {
                    return false;
                }
                else
                {
                    throw;
                }
            }
        }

        public async Task<bool> DeleteCompanyAsync(string id)
        {
            var company = await _context.Companies.FindAsync(id);
            if (company == null)
            {
                return false;
            }

            _context.Companies.Remove(company);
            await _context.SaveChangesAsync();
            _logger.LogInformation("Company with ID {CompanyId} deleted.", id);
            return true;
        }

        private async Task<bool> CompanyExists(string id)
        {
            return await _context.Companies.AnyAsync(e => e.CompanyId == id);
        }
    }
}