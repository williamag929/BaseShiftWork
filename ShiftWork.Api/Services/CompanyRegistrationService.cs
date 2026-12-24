using System;
using System.Threading.Tasks;
using ShiftWork.Api.Data;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public record NewCompany(string Name, string Email, string? Phone, string TimeZone, bool OwnerIsEmployee = false);
    public record NewOwner(string Uid, string Email, string DisplayName, bool EmailVerified = false, Guid? AccountId = null);

    public interface ICompanyRegistrationService
    {
        /// <summary>Creates the company with its trial, its Admin and the example data. All or nothing.</summary>
        Task<(Company Company, CompanyUser Owner)> CreateAsync(NewCompany company, NewOwner owner);
    }

    public class CompanyRegistrationService : ICompanyRegistrationService
    {
        private readonly ShiftWorkContext _context;
        private readonly ISandboxService _sandbox;
        private readonly IRoleSeedService _roles;

        public CompanyRegistrationService(ShiftWorkContext context, ISandboxService sandbox, IRoleSeedService roles)
        {
            _context = context;
            _sandbox = sandbox;
            _roles = roles;
        }

        public async Task<(Company Company, CompanyUser Owner)> CreateAsync(NewCompany request, NewOwner owner)
        {
            // Someone else may already be saving everything together, such as confirming an email.
            await using var transaction = _context.Database.CurrentTransaction == null ? await _context.Database.BeginTransactionAsync() : null;

            var company = new Company
            {
                CompanyId = Guid.NewGuid().ToString(),
                Name = request.Name,
                Email = request.Email,
                PhoneNumber = request.Phone ?? string.Empty,
                Address = string.Empty,
                TimeZone = request.TimeZone,
                Plan = "Free",
                OnboardingStatus = owner.EmailVerified ? "Verified" : "Pending"
            };
            PlanCatalog.StartTrial(company, DateTime.UtcNow);
            _context.Companies.Add(company);
            _context.CompanySettings.Add(CompanySettingsService.ForNewCompany(company.CompanyId, company.TimeZone));
            _context.BreakRuleVersions.Add(BreakRuleVersion.ForNewCompany(company.CompanyId));
            await _context.SaveChangesAsync();

            var user = new CompanyUser
            {
                CompanyUserId = Guid.NewGuid().ToString(),
                Uid = owner.Uid,
                Email = owner.Email,
                DisplayName = owner.DisplayName,
                PhotoURL = string.Empty,
                CompanyId = company.CompanyId,
                EmailVerified = owner.EmailVerified,
                AccountId = owner.AccountId
            };
            _context.CompanyUsers.Add(user);
            await _context.SaveChangesAsync();

            // Permission checks read UserRoles, so the role must be granted there; it must also belong to
            // THIS company, never another tenant's "Owner"/"Admin" role.
            var adminRole = await _roles.EnsureCompanyAdminAsync(company.CompanyId, user.CompanyUserId);

            // The phone app works from an employee record: without one, whoever created the company there couldn't get in.
            Person? person = null;
            if (request.OwnerIsEmployee && owner.AccountId != null)
            {
                person = new Person { CompanyId = company.CompanyId, Name = owner.DisplayName, Email = owner.Email, Status = "Active", AccountId = owner.AccountId };
                _context.Persons.Add(person);
                await _context.SaveChangesAsync();
            }

            _context.CompanyUserProfiles.Add(new CompanyUserProfile
            {
                CompanyUserId = user.CompanyUserId,
                CompanyId = company.CompanyId,
                RoleId = adminRole.RoleId,
                PersonId = person?.PersonId,
                IsActive = true,
                AssignedAt = DateTime.UtcNow,
                AssignedBy = "system",
                LastUpdatedBy = "system",
                LastUpdatedAt = DateTime.UtcNow
            });
            await _context.SaveChangesAsync();

            await _sandbox.SeedSandboxDataAsync(company.CompanyId);
            if (transaction != null) await transaction.CommitAsync();
            return (company, user);
        }
    }
}
