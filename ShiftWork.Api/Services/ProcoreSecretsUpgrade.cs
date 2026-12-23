using System.Threading.Tasks;
using ShiftWork.Api.Data;
using ShiftWork.Api.Helpers;

namespace ShiftWork.Api.Services
{
    public static class ProcoreSecretsUpgrade
    {
        public static Task RunAsync(ShiftWorkContext context, ProcoreSecrets secrets) => Task.CompletedTask;
    }
}
