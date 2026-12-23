using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Data;

namespace ShiftWork.Api.Services
{
    /// <summary>Once a minute, looks for people who forgot to clock in or out.</summary>
    public class ClockReminderHostedService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly TimeProvider _time;
        private readonly ILogger<ClockReminderHostedService> _logger;

        public ClockReminderHostedService(IServiceScopeFactory scopes, TimeProvider time, ILogger<ClockReminderHostedService> logger)
        {
            _scopes = scopes;
            _time = time;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), _time);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    using var scope = _scopes.CreateScope();
                    var companies = await scope.ServiceProvider.GetRequiredService<ShiftWorkContext>().DeviceTokens
                        .Select(d => d.CompanyId).Distinct().ToListAsync(stoppingToken);
                    foreach (var companyId in companies) await RemindAsync(companyId);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Looking for clock reminders failed. It is tried again in a minute.");
                }
            }
        }

        // Its own scope: a problem in one company must not stop the others.
        private async Task RemindAsync(string companyId)
        {
            try
            {
                using var scope = _scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IAttendanceService>().RemindAsync(companyId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Clock reminders of company {CompanyId} failed.", companyId);
            }
        }
    }
}
