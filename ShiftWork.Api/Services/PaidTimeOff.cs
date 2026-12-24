using System;
using System.Collections.Generic;
using System.Linq;

namespace ShiftWork.Api.Services
{
    /// <summary>Which time off types a company pays, and so go in its payroll file. Unpaid is never one.</summary>
    public static class PaidTimeOff
    {
        public static readonly string[] Choices = { "Vacation", "Sick", "PTO", "Personal" };
        private const string Default = "Vacation,PTO";

        public static List<string> Of(string? stored) => Only((stored ?? Default).Split(','));

        public static string Store(IEnumerable<string> types) => string.Join(",", Only(types));

        private static List<string> Only(IEnumerable<string> types) =>
            Choices.Where(c => types.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
    }
}
