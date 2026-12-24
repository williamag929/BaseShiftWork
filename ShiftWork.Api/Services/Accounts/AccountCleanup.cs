using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Data;

namespace ShiftWork.Api.Services.Accounts
{
    /// <summary>Once a day: sign-in history, ended sessions, clock reminders, error reports and links older than 90 days.</summary>
    public class AccountCleanup : BackgroundService
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly TimeProvider _clock;
        private readonly ILogger<AccountCleanup> _logger;

        public AccountCleanup(IServiceScopeFactory scopes, TimeProvider clock, ILogger<AccountCleanup> logger)
        {
            _scopes = scopes;
            _clock = clock;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromHours(24), _clock);
            do
            {
                try
                {
                    using var scope = _scopes.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<ShiftWorkContext>();
                    var limit = _clock.GetUtcNow().UtcDateTime.AddDays(-90);
                    await db.SignInEvents.Where(e => e.At < limit).ExecuteDeleteAsync(stoppingToken);
                    await db.AccountTokens.Where(t => t.ExpiresAt < limit).ExecuteDeleteAsync(stoppingToken);
                    await db.ClockReminders.Where(r => r.SentAt < limit).ExecuteDeleteAsync(stoppingToken);
                    await db.ErrorReports.Where(r => r.LastSeen < limit).ExecuteDeleteAsync(stoppingToken);
                    // Sign-ups that never confirmed the email.
                    await db.Users.Where(a => !a.EmailConfirmed && a.PasswordHash == null && !a.MustResetPassword && a.CreatedAt < limit &&
                        !db.Persons.Any(p => p.AccountId == a.Id) && !db.CompanyUsers.Any(u => u.AccountId == a.Id)).ExecuteDeleteAsync(stoppingToken);
                    await db.AccountSessions.Where(s => s.ExpiresAt < limit || s.EndedAt < limit).ExecuteDeleteAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Account cleanup failed. It runs again tomorrow.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
    }
}
