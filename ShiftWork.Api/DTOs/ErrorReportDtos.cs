namespace ShiftWork.Api.DTOs
{
    /// <summary>What an app says about an error of its own. Every text is cut and scrubbed before it is kept.</summary>
    public record ErrorReportRequest(string? App, string? AppVersion, string? Platform, string? OsVersion, string? DeviceModel,
        string? Screen, string? Message, string? Stack, bool Fatal, string? CompanyId = null);
}
