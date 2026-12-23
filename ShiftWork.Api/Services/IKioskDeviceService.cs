using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;

namespace ShiftWork.Api.Services
{
    public enum KioskAccess { Allowed, KeyRefused, ActivationRequired }

    public enum KioskActivationStatus { Ok, InvalidCode, OtherCompany }

    public record KioskActivationResult(KioskActivationStatus Status, KioskActivationDto? Activation = null);

    public interface IKioskDeviceService
    {
        Task<KioskDeviceCodeDto> CreateAsync(string companyId, string name);
        Task<KioskActivationResult> ActivateAsync(string code, string? expectedCompanyId);
        Task<List<KioskDeviceDto>> ListAsync(string companyId);
        Task<bool> RevokeAsync(string companyId, int kioskDeviceId);
        Task<bool> GetRequireKeyAsync(string companyId);
        Task SetRequireKeyAsync(string companyId, bool required);

        /// <summary>Whether a kiosk request about this company may go on.</summary>
        Task<KioskAccess> CheckAsync(string companyId, string? key, ClaimsPrincipal user, int? locationId = null);

        Task<int?> IdOfKeyAsync(string key);

        Task<bool> AnswersBelongToCallerAsync(IReadOnlyCollection<KioskAnswer> answers, ClaimsPrincipal user);
        Task<string?> CompanyOfPersonAsync(int personId);
    }
}
