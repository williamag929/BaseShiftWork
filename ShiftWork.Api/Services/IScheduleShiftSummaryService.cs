using System;
using ShiftWork.Api.DTOs;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ShiftWork.Api.Services
{
    public interface IScheduleShiftSummaryService
    {
        Task<List<ScheduleShiftSummaryDto>> GetScheduleShiftSummary(string companyId, DateTime startDate, DateTime endDate, int? locationId, int? personId);

        /// <summary>The company's pay period on a day (today when null) and the one before it.</summary>
        Task<PayPeriodsDto> GetPayPeriodsAsync(string companyId, DateOnly? day = null);
    }
}
