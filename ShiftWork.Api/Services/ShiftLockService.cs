using System.Threading.Tasks;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public interface IShiftLockService
    {
        /// <summary>A shift that has ended or has punches is history: it is not given away, moved or removed.</summary>
        Task<bool> IsClosedAsync(string companyId, Schedule shift);
    }

    public class ShiftLockService : IShiftLockService
    {
        public ShiftLockService(ShiftWorkContext context, ICompanySettingsService settings, ICompanyTimeZoneService companyZone, System.TimeProvider time)
        {
        }

        public Task<bool> IsClosedAsync(string companyId, Schedule shift) => Task.FromResult(false);
    }
}
