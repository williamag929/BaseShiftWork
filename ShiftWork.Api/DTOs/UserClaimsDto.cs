using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace ShiftWork.Api.DTOs
{
    public class UserClaimsDto
    {
        public string CompanyId { get; set; } = string.Empty;
        public string UserId { get; set; } = string.Empty;
        public List<string> Roles { get; set; } = new List<string>();
        public List<string> Permissions { get; set; } = new List<string>();
        public int PermissionsVersion { get; set; }
        public string? Theme { get; set; }
    }

    public class SetThemeDto
    {
        [Required]
        [RegularExpression("^(patina|blue|vest|moss)$")]
        public string Theme { get; set; } = string.Empty;
    }
}
