using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;

namespace ShiftWork.Api.Services
{
    public interface IShiftCheckService
    {
        /// <summary>What stands in the way of each shift; the shifts of one call count against each other.</summary>
        Task<ShiftCheckResponse> CheckAsync(string companyId, IReadOnlyList<ShiftDraftDto> shifts);

        /// <summary>Who could take this shift, the best first.</summary>
        Task<IReadOnlyList<ShiftCandidateDto>> CandidatesAsync(string companyId, ShiftDraftDto shift);
    }

    public class ShiftCheckService : IShiftCheckService
    {
        public ShiftCheckService(ShiftWorkContext context, ICompanySettingsService settings, IScheduleValidationService validation, IPlannedShiftService planned)
        {
        }

        public Task<ShiftCheckResponse> CheckAsync(string companyId, IReadOnlyList<ShiftDraftDto> shifts) =>
            Task.FromResult(new ShiftCheckResponse(false, new()));

        public Task<IReadOnlyList<ShiftCandidateDto>> CandidatesAsync(string companyId, ShiftDraftDto shift) =>
            Task.FromResult<IReadOnlyList<ShiftCandidateDto>>(Array.Empty<ShiftCandidateDto>());
    }
}
