using System.Collections.Generic;
using System.Threading.Tasks;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public interface ISeatRuleService
    {
        Task<IReadOnlyList<SeatRuleDto>> GetAsync(string companyId);

        /// <summary>Null when the company has no such site.</summary>
        Task<SeatRuleDto?> SetAsync(string companyId, int locationId, bool fixedSeats);

        /// <summary>A fixed seat whose person cannot come: it is given to somebody else, not removed or published.</summary>
        Task<bool> MustBeRefilledAsync(string companyId, Schedule shift);
    }

    public class SeatRuleService : ISeatRuleService
    {
        public SeatRuleService(ShiftWorkContext context, IPlannedShiftService planned)
        {
        }

        public Task<IReadOnlyList<SeatRuleDto>> GetAsync(string companyId) => Task.FromResult<IReadOnlyList<SeatRuleDto>>(new List<SeatRuleDto>());

        public Task<SeatRuleDto?> SetAsync(string companyId, int locationId, bool fixedSeats) => Task.FromResult<SeatRuleDto?>(null);

        public Task<bool> MustBeRefilledAsync(string companyId, Schedule shift) => Task.FromResult(false);
    }
}
