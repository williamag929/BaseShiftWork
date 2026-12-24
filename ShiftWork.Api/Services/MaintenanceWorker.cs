using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ShiftWork.Api.Services
{
    /// <summary>Every ten minutes: files that still have to be removed, and the sum of errors not emailed one by one.</summary>
    public class MaintenanceWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly ErrorReportAlerts _alerts;
        private readonly TimeProvider _clock;
        private readonly ILogger<MaintenanceWorker> _logger;

        public MaintenanceWorker(IServiceScopeFactory scopes, ErrorReportAlerts alerts, TimeProvider clock, ILogger<MaintenanceWorker> logger)
        {
            _scopes = scopes;
            _alerts = alerts;
            _clock = clock;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(10), _clock);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    _alerts.Flush();
                    using var scope = _scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<IFileDeletions>().RunDueAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Maintenance failed. It runs again in ten minutes.");
                }
            }
        }
    }
}
