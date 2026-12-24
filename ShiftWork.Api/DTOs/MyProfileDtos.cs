namespace ShiftWork.Api.DTOs
{
    public record MyProfileDto(string Name, string Email, string? PhoneNumber, string? PreferredLanguage, string? PhotoUrl, string? EmployeeNumber,
        bool CanEditName = false);

    /// <summary>What a person may change of their own record. A field not sent stays as it is.</summary>
    public class MyProfileChangesDto
    {
        public string? Name { get; set; }
        public string? PhoneNumber { get; set; }
        public string? PreferredLanguage { get; set; }
        public string? PhotoUrl { get; set; }
    }
}
