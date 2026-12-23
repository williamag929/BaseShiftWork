using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    public interface IKioskService
    {
        Task<KioskRefusedPageDto> GetRefusedPunchesAsync(string companyId, int page = 1, SiteScope? scope = null);

        Task<bool> MarkRefusedPunchReviewedAsync(string companyId, int refusedPunchId);

        // ── Public (kiosk device / mobile) ──────────────────────────────────────
        Task<List<KioskQuestionDto>> GetActiveQuestionsAsync(string companyId);
        Task PostAnswersAsync(List<KioskAnswer> answers);
        /// <summary>Returns lightweight employee list for display on a kiosk device.</summary>
        Task<List<KioskEmployeeDto>> GetKioskEmployeesAsync(string companyId);
        /// <summary>The same list, of the people a site-limited member may see.</summary>
        Task<List<KioskEmployeeDto>> GetKioskEmployeesOfAsync(string companyId, IReadOnlyCollection<int> personIds);
        /// <summary>Returns the site's PIN/photo switches, or null when the location is not in the company.</summary>
        Task<KioskConfigDto?> GetKioskConfigAsync(string companyId, int locationId);
        /// <summary>Creates a shift event and optionally persists kiosk answers atomically.</summary>
        Task<KioskClockResponse> ClockFromKioskAsync(string companyId, KioskClockRequest request);

        // ── Management (authenticated managers) ────────────────────────────────
        Task<List<KioskQuestionDto>> GetAllQuestionsAsync(string companyId);
        Task<KioskQuestionDto> GetQuestionAsync(string companyId, int questionId);
        Task<KioskQuestionDto> CreateQuestionAsync(string companyId, CreateKioskQuestionDto dto);
        Task<KioskQuestionDto> UpdateQuestionAsync(string companyId, int questionId, UpdateKioskQuestionDto dto);
        Task DeleteQuestionAsync(string companyId, int questionId);
    }
}
