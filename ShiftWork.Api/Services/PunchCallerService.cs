using System;
using System.Security.Claims;
using System.Threading.Tasks;
using ShiftWork.Api.Data;

namespace ShiftWork.Api.Services
{
    /// <summary>Who is punching inside a company, and whether they may write and correct other people's times.</summary>
    public record PunchCaller(int? PersonId, bool MayCorrect);

    public interface IPunchCallerService
    {
        Task<PunchCaller> ResolveAsync(ClaimsPrincipal user, string companyId);
    }

    public class PunchCallerService : IPunchCallerService
    {
        private readonly ShiftWorkContext _context;

        public PunchCallerService(ShiftWorkContext context) => _context = context;

        public Task<PunchCaller> ResolveAsync(ClaimsPrincipal user, string companyId) => throw new NotImplementedException();
    }
}
