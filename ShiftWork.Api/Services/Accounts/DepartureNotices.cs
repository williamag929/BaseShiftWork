using System.Collections.Generic;
using System.Threading.Tasks;

namespace ShiftWork.Api.Services.Accounts
{
    /// <summary>Somebody of a company deleted their account.</summary>
    public record Departure(string CompanyId, string Name);

    public interface IDepartureNotices
    {
        /// <summary>After the fact. Throws when they could not be told, so that it is tried again.</summary>
        Task TellAsync(IReadOnlyList<Departure> departures);
    }

    public class DepartureNotices : IDepartureNotices
    {
        private readonly PushNotificationService _notifications;

        public DepartureNotices(PushNotificationService notifications)
        {
            _notifications = notifications;
        }

        public async Task TellAsync(IReadOnlyList<Departure> departures)
        {
            foreach (var departure in departures)
                await _notifications.NotifyPersonLeftAsync(departure.CompanyId, departure.Name);
        }
    }
}
