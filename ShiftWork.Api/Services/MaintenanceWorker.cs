using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Services.Accounts;

namespace ShiftWork.Api.Services
{
    /// <summary>Every ten minutes, and when asked: what account deletions left to do, and the sum of errors not emailed one by one.</summary>
    public class MaintenanceWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly ErrorReportAlerts _alerts;
        private readonly MaintenanceSignal _signal;
        private readonly ILogger<MaintenanceWorker> _logger;

        public MaintenanceWorker(IServiceScopeFactory scopes, ErrorReportAlerts alerts, MaintenanceSignal signal, ILogger<MaintenanceWorker> logger)
        {
            _scopes = scopes;
            _alerts = alerts;
            _signal = signal;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Soon after starting: a restart may have left work behind.
            var wait = TimeSpan.FromSeconds(30);
            while (!stoppingToken.IsCancellationRequested)
            {
                await _signal.WaitAsync(wait, stoppingToken);
                wait = TimeSpan.FromMinutes(10);
                try
                {
                    _alerts.Flush();
                    using var scope = _scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<IAfterDeletion>().RunDueAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Maintenance failed. It runs again in ten minutes.");
                }
            }
        }
    }
}
