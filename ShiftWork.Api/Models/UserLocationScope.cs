namespace ShiftWork.Api.Models
{
    /// <summary>A site assigned to a member whose role does not reach every site.</summary>
    public class UserLocationScope
    {
        public int UserLocationScopeId { get; set; }
        public string CompanyId { get; set; } = string.Empty;
        public string CompanyUserId { get; set; } = string.Empty;
        public int LocationId { get; set; }
    }
}
