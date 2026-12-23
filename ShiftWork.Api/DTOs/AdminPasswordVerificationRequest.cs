namespace ShiftWork.Api.DTOs
{
    public class AdminPasswordVerificationRequest
    {
        public string Password { get; set; } = string.Empty;
    }

    /// <param name="Reason">Why not: "wrong", "not_set" or "too_many".</param>
    public record AdminPasswordResultDto(bool Verified, string? Reason);
}
