using System;
using System.ComponentModel.DataAnnotations;

namespace ShiftWork.Api.Models
{
    public class CompanyUser
    {
        public string CompanyUserId { get; set; }
        public string Uid { get; set; }
        public string Email { get; set; }
        public string DisplayName { get; set; }
        public string? PhotoURL { get; set; }
        public bool EmailVerified { get; set; }
        public string CompanyId { get; set; }
        public Company Company { get; set; }
        public bool IsActive { get; set; } = true;
        public Guid? AccountId { get; set; }
        /// <summary>Colors of the web for this person. Null is the default theme.</summary>
        [MaxLength(16)]
        public string? Theme { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}