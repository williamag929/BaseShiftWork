using System.ComponentModel.DataAnnotations;

namespace ShiftWork.Api.Models
{
    /// <summary>The company's key pair: tablets seal a PIN with the public half, only the server can open it.</summary>
    public class KioskPinKey
    {
        [Key, MaxLength(450)]
        public string CompanyId { get; set; } = string.Empty;
        public string PublicKey { get; set; } = string.Empty;
        public string PrivateKey { get; set; } = string.Empty;
    }
}
