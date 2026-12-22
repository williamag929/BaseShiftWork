using System.Threading.Tasks;
using ShiftWork.Api.DTOs;

namespace ShiftWork.Api.Services
{
    public interface IAnalyticsService
    {
        Task<AnalyticsResponseDto> GetHoursSummaryAsync(string companyId, AnalyticsQueryDto query);
        Task<AnalyticsResponseDto> GetScheduleCoverageAsync(string companyId, AnalyticsQueryDto query);
        Task<AnalyticsResponseDto> GetAttendanceAsync(string companyId, AnalyticsQueryDto query);
        Task<AnalyticsResponseDto> GetVarianceAsync(string companyId, AnalyticsQueryDto query);
        Task<AnalyticsKpisDto> GetKpisAsync(string companyId, AnalyticsQueryDto query);
        Task<AnalyticsDrilldownResultDto> GetDrilldownAsync(string companyId, AnalyticsQueryDto query, string? bucket, int page, int pageSize);
    }
}
