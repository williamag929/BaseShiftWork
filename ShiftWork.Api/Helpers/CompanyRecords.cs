using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;

namespace ShiftWork.Api.Helpers
{
    /// <summary>A person or a site the company's own rules don't allow. The code is what the apps translate.</summary>
    public class RecordRefusedException : Exception
    {
        public RecordRefusedException(string code, bool conflict = false, bool inactive = false, int? matchId = null) : base(code)
        {
            Code = code;
            Conflict = conflict;
            Inactive = inactive;
            MatchId = matchId;
        }

        public string Code { get; }
        /// <summary>True when it clashes with what is already there (409), false when the value is wrong (400).</summary>
        public bool Conflict { get; }
        public bool Inactive { get; }
        public int? MatchId { get; }

        public object ToResponseBody() => new { code = Code, inactive = Inactive, matchId = MatchId, message = Code };
    }

    public static class CompanyRecords
    {
        private static readonly Regex Email = new(@"^[^\s@<>()\[\]{},;:""\\]+@[^\s@<>()\[\]{},;:""\\]+\.[A-Za-z]{2,}$", RegexOptions.Compiled);
        private static readonly Regex Extension = new(@"\s*(?:ext\.?|extensi[oó]n|x|#)\s*\d+\s*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static bool IsEmail(string email) => Email.IsMatch(email) && !email.Contains("..") && !email.StartsWith('.');

        /// <summary>Trimmed, or null when empty. Refused when a payroll file could not carry it as typed.</summary>
        public static string? EmployeeNumber(string? typed)
        {
            var number = typed?.Trim();
            if (string.IsNullOrEmpty(number)) return null;
            // A spreadsheet runs a cell that starts like a formula, and escaping it would change the number.
            if (number.Length > 32 || "=+-@".Contains(number[0]) || number.Any(char.IsControl))
                throw new RecordRefusedException("person_employee_number_invalid");
            return number;
        }

        /// <summary>The number without its extension and without the 1 of the United States. Short numbers tell nobody apart.</summary>
        public static string PhoneKey(string? phone)
        {
            var digits = Regex.Replace(Extension.Replace(phone ?? string.Empty, string.Empty), @"\D", string.Empty);
            if (digits.Length == 11 && digits[0] == '1') digits = digits[1..];
            return digits.Length < 7 ? string.Empty : digits;
        }

        /// <summary>
        /// Looking and saving as one, so two requests at once can't both find nothing. One lock per company and kind.
        /// </summary>
        public static async Task<T> OneAtATimeAsync<T>(this ShiftWorkContext context, string kind, string companyId, Func<Task<T>> work)
        {
            if (!context.Database.IsNpgsql() || context.Database.CurrentTransaction != null) return await work();

            await using var transaction = await context.Database.BeginTransactionAsync();
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({$"{kind}|{companyId}"}, 0))");
            var result = await work();
            await transaction.CommitAsync();
            return result;
        }
    }
}
