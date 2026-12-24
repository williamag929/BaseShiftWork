using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace ShiftWork.Api.Services.Accounts
{
    /// <summary>Somebody of a company deleted their account.</summary>
    public record Departure(string CompanyId, string Name);

    public interface IDepartureNotices
    {
        /// <summary>After the fact: a notice that fails is logged and nothing else changes.</summary>
        Task TellAsync(IReadOnlyList<Departure> departures);
    }

    public class DepartureNotices : IDepartureNotices
    {
        private readonly PushNotificationService _notifications;
        private readonly ILogger<DepartureNotices> _logger;

        public DepartureNotices(PushNotificationService notifications, ILogger<DepartureNotices> logger)
        {
            _notifications = notifications;
            _logger = logger;
        }

        public async Task TellAsync(IReadOnlyList<Departure> departures)
        {
            foreach (var departure in departures)
            {
                try
                {
                    await _notifications.NotifyPersonLeftAsync(departure.CompanyId, departure.Name);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Could not tell the administrators of {CompanyId} that somebody left.", departure.CompanyId);
                }
            }
        }
    }
}
