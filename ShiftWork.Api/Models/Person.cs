using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using ShiftWork.Api.Data;
using AuditInterceptor = ShiftWork.Api.Data.AuditInterceptor;

namespace ShiftWork.Api.Models
{
    public class Person : BaseEntity
    {
        public int PersonId { get; set; }
        public string Name { get; set; }
        public string Email { get; set; }
        public string CompanyId { get; set; }
        public string? PhoneNumber { get; set; }
        public string? Address { get; set; }
        [JsonIgnore]
        public string? Pin { get; set; }
        public string? City { get; set; }
        public string? State { get; set; }
        public string? Region { get; set; }
        public string? Street { get; set; }
        public string? Building { get; set; }
        public string? Floor { get; set; }   
        public string Status { get; set; } = "Active"; // Default status
        // Real-time shift status (e.g., OnShift, OffShift). Updated via ShiftEvents/PeopleService.
        public string? StatusShiftWork { get; set; }
        public string? PhotoUrl { get; set; }
        /// <summary>Procore's worker id.</summary>
        public string? ExternalCode { get; set; }
        /// <summary>The number payroll knows the person by. Text, so leading zeros stay.</summary>
        [System.ComponentModel.DataAnnotations.MaxLength(32)]
        public string? EmployeeNumber { get; set; }
        /// <summary>Tablet punches made before this were typed with another PIN.</summary>
        public DateTime? PinChangedAt { get; set; }
        public DateTime? LastUpdatedAt { get; set; } = DateTime.UtcNow; // Default to current time
        public string? LastUpdatedBy { get; set; } = "User";// Default to 'User' or any other default value you prefer
        
        /// <summary>
        /// DEPRECATED: Use UserRole table instead. This field is maintained for backward compatibility only.
        /// </summary>
        [Obsolete("Use UserRole table instead. Single role assignment via Person.RoleId is deprecated.", false)]
        public int? RoleId { get; set; } // Optional, if this person has a specific role
        public Company Company { get; set; }
        public ICollection<PersonCrew> PersonCrews { get; set; }

        // PTO configuration (MVP): optional per-person accrual and starting balance
        public decimal? PtoAccrualRatePerMonth { get; set; } // hours per month
        public decimal? PtoStartingBalance { get; set; } // initial hours
        public DateTime? PtoStartDate { get; set; } // accrual start date
        public DateTime? PtoLastAccruedAt { get; set; } // last time accrual entries were generated

        /// <summary>
        /// Marks this record as sandbox/demo data seeded during onboarding.
        /// Default false — all existing records are unaffected.
        /// </summary>
        public bool IsSandbox { get; set; } = false;

        /// <summary>When true, this employee is never asked for a photo at a kiosk, at any site.</summary>
        public bool PhotoExempt { get; set; } = false;

        /// <summary>
        /// BCrypt-hashed password for direct API authentication (Firebase auth disabled).
        /// Null when the person has no API password set.
        /// </summary>
        [JsonIgnore]
        public string? PasswordHash { get; set; }

        [JsonIgnore]
        public System.Guid? AccountId { get; set; }
        /// <summary>When the person deleted their account. Punches that arrive later keep their time and nothing that says more.</summary>
        public System.DateTime? ErasedAt { get; set; }
        /// <summary>When somebody erased was made active again: what is punched from then on is stored whole.</summary>
        public System.DateTime? ReturnedAt { get; set; }

        /// <summary>
        /// UI language preference: "en" or "es". Null = inherit CompanySettings.DefaultLanguage.
        /// </summary>
        public string? PreferredLanguage { get; set; }
    }
}