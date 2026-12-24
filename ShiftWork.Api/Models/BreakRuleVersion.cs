using System;

namespace ShiftWork.Api.Models
{
    /// <summary>The company's automatic break from one local day on. Days before the first change keep the row dated at the beginning of time.</summary>
    public class BreakRuleVersion
    {
        public int BreakRuleVersionId { get; set; }
        public string CompanyId { get; set; } = string.Empty;
        public DateOnly EffectiveFrom { get; set; }
        public int Minutes { get; set; }
        public bool OnceADay { get; set; }
        /// <summary>Taken only when the day, or the shift, is longer than this. 0 = always.</summary>
        public decimal MinHours { get; set; }

        public static BreakRuleVersion ForNewCompany(string companyId) =>
            new() { CompanyId = companyId, EffectiveFrom = DateOnly.MinValue, Minutes = 30, OnceADay = true, MinHours = 6 };
    }
}
