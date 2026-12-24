namespace ShiftWork.Api.DTOs
{
    /// <summary>Null means no limit.</summary>
    public record AppVersionDto(string? Minimum, string? Latest, string? StoreUrl);
}
