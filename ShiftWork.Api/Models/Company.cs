using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ShiftWork.Api.Models
{
    public class Company
    {
        public string CompanyId { get; set; }
        public string Name { get; set; }
        public string Address { get; set; }
        public string PhoneNumber { get; set; }
        public string Email { get; set; }
        public string? Website { get; set; }
        public string? ExternalCode { get; set; }
        public string TimeZone { get; set; }
        public string? Currency { get; set; }
        public string? LogoUrl { get; set; }
        public string? Settings { get; set; }

        // Onboarding & plan fields (added for registration/onboarding feature)
        public string? Plan { get; set; }                  // Paid tier from Stripe: "Free" | "Starter" | "Pro" | "Business"
        [Obsolete("Replaced by TrialEndsAt / SubscriptionStatus. Dropped in a later release.")]
        public DateTime? PlanExpiresAt { get; set; }
        public string? OnboardingStatus { get; set; }      // "Pending" | "Verified" | "Complete"
        [JsonIgnore] // billing identifiers are never exposed to API clients
        public string? StripeCustomerId { get; set; }      // Stripe customer reference
        [JsonIgnore]
        public string? StripeSubscriptionId { get; set; }  // Stripe subscription reference
        public DateTime? TrialEndsAt { get; set; }
        [JsonIgnore]
        public string? SubscriptionStatus { get; set; }
        // Display only ("renews on"); access decisions never read this.
        [JsonIgnore]
        public DateTime? CurrentPeriodEnd { get; set; }
        /// <summary>Set when its only administrator deleted their account and nobody else was left.</summary>
        [JsonIgnore]
        public DateTime? ClosedAt { get; set; }
        public ICollection<Location> Locations { get; set; }
        public ICollection<Person> People { get; set; }
        public ICollection<Role> Roles { get; set; }
        public ICollection<Schedule> Schedules { get; set; }
        public ICollection<TaskShift> TaskShifts { get; set; }
        public ICollection<Crew> Crews { get; set; }
    }
}