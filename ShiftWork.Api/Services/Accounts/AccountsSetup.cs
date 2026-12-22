using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services.Accounts
{
    public static class AccountsSetup
    {
        /// <summary>Loqzen's own accounts. Identity keeps users, passwords and the second step; roles stay in our own tables.</summary>
        public static IServiceCollection AddLoqzenAccounts(this IServiceCollection services)
        {
            services.AddIdentityCore<Account>(options =>
                {
                    options.User.AllowedUserNameCharacters = string.Empty; // the user name is the email
                    // Version 3 only adds passkeys, which we don't use. See AccountModelConfiguration.
                    options.Stores.SchemaVersion = IdentitySchemaVersions.Version2;
                })
                .AddEntityFrameworkStores<ShiftWorkContext>()
                .AddTokenProvider<AuthenticatorTokenProvider<Account>>(TokenOptions.DefaultAuthenticatorProvider);

            services.AddScoped<IPasswordHasher<Account>, AccountPasswordHasher>();
            services.AddSingleton<UnknownEmailLock>();
            services.AddSingleton<IAccountEmails, AccountEmails>();
            services.AddScoped<ICompanyRegistrationService, CompanyRegistrationService>();
            services.AddScoped<IAccountTokenService, AccountTokenService>();
            services.AddScoped<IAccountSessionService, AccountSessionService>();
            services.AddScoped<IAccountService, AccountService>();
            services.AddScoped<ISecondStepService, SecondStepService>();
            services.AddScoped<IInvitationService, InvitationService>();
            services.AddScoped<AccountBackfill>();
            services.AddScoped<IClaimsTransformation, AccountClaimsTransformation>();
            return services;
        }
    }
}
