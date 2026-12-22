using ShiftWork.Api.DTOs;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ShiftWork.Api.Services
{
    public interface IScheduleShiftSummaryService
    {
        Task<List<ScheduleShiftSummaryDto>> GetScheduleShiftSummary(string companyId, DateTime startDate, DateTime endDate, int? locationId, int? personId);
    }
}
