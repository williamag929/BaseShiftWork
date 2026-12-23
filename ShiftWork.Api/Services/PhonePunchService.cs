using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using System;
using System.Threading.Tasks;

namespace ShiftWork.Api.Services
{
    public interface IPhonePunchService
    {
        Task<PhonePunchResponse> PunchAsync(string companyId, int personId, PhonePunchRequest request);
    }

    public class PhonePunchRejectedException : Exception
    {
        public int StatusCode { get; }
        public string Code { get; }

        public PhonePunchRejectedException(int statusCode, string code, string message) : base(message)
        {
            StatusCode = statusCode;
            Code = code;
        }
    }

    public class PhonePunchService : IPhonePunchService
    {
        public PhonePunchService(ShiftWorkContext context, IShiftEventService shiftEventService)
        {
        }

        public Task<PhonePunchResponse> PunchAsync(string companyId, int personId, PhonePunchRequest request) =>
            throw new NotImplementedException();
    }
}
