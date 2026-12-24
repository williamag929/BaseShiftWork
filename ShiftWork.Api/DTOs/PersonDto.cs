namespace ShiftWork.Api.DTOs
{
    public class PersonDto
    {
        public int PersonId { get; set; }
        public string Name { get; set; }
        public string Email { get; set; }
        public string CompanyId { get; set; }
        public string? Pin { get; set; }
        public bool PhotoExempt { get; set; }
        /// <summary>
        /// Write-only: plain-text password to set for mobile app login.
        /// Never included in API responses — only accepted on create/update.
        /// </summary>
        public string? Password { get; set; }
        public string? Address { get; set; }
        public string? City { get; set; }
        public string? State { get; set; }
        public string? Region { get; set; }
        public string? Street { get; set; }
        public string? Building { get; set; }
        public string? Floor { get; set; }
        public string Status { get; set; } = "Active"; // e.g., Active, Inactive, Scheduled, ShiftEarly, ShiftLate,
    public string? StatusShiftWork { get; set; }
        public string? PhotoUrl { get; set; }
        public string? PhoneNumber { get; set; }
        public int? RoleId { get; set; } // Foreign key to Role
        public string? ExternalCode { get; set; }
        /// <summary>On an update, left out keeps the stored one and empty clears it.</summary>
        public string? EmployeeNumber { get; set; }
        
        /// <summary>
        /// UI language preference: "en" or "es". Null = inherit CompanySettings.DefaultLanguage.
        /// </summary>
        public string? PreferredLanguage { get; set; }

        // PTO configuration fields (optional)
        public decimal? PtoAccrualRatePerMonth { get; set; }
        public decimal? PtoStartingBalance { get; set; }
        public DateTime? PtoStartDate { get; set; }
        public DateTime? PtoLastAccruedAt { get; set; }
        
        // Consider if you need related entities like PersonCrews in the DTO.  If so, add them.
        // public ICollection<PersonCrew> PersonCrews { get; set; } 
    }
}