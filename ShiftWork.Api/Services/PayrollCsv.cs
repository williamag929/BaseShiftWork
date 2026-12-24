using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ShiftWork.Api.DTOs;

namespace ShiftWork.Api.Services
{
    /// <summary>The payroll file. Columns and formats don't follow the language: Docs/payroll-file.md lists them.</summary>
    public static class PayrollCsv
    {
        public static byte[] Write(PayrollExportDto file)
        {
            var byDay = file.Shape == "day";
            var lines = new List<string>
            {
                "Employee Number,Employee Name,Period Start,Period End," + (byDay ? "Date," : "")
                    + "Site,Cost Code,Cost Code Name,Regular Hours,Overtime Hours,Time Off Hours,Time Off Type,Approved By",
            };
            foreach (var row in file.Rows)
            {
                var cells = new List<string> { Quote(row.EmployeeNumber), Text(row.EmployeeName), Day(file.From), Day(file.To) };
                if (byDay) cells.Add(row.Date is { } date ? Day(date) : "");
                cells.AddRange(new[]
                {
                    Text(row.Site), Text(row.CostCode), Text(row.CostCodeName), Hours(row.RegularHours), Hours(row.OvertimeHours),
                    Hours(row.TimeOffHours), Text(row.TimeOffType), Text(row.ApprovedBy),
                });
                lines.Add(string.Join(",", cells));
            }
            var encoding = new UTF8Encoding(true);
            return encoding.GetPreamble().Concat(encoding.GetBytes(string.Join("\r\n", lines) + "\r\n")).ToArray();
        }

        public static string FileName(string companyName, DateOnly from, DateOnly to, PayrollShape shape)
        {
            var plain = new string(companyName.Normalize(NormalizationForm.FormD)
                .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
            var company = Regex.Replace(plain, "[^A-Za-z0-9]+", "-").Trim('-');
            if (company.Length > 40) company = company[..40].TrimEnd('-');
            if (company.Length == 0) company = "company";
            return $"loqzen-payroll-{company}-{Day(from)}_{Day(to)}-{(shape == PayrollShape.Day ? "by-day" : "totals")}.csv";
        }

        private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        private static string Hours(decimal hours) => hours.ToString("0.00", CultureInfo.InvariantCulture);

        // Names are typed by people, and a spreadsheet runs a cell that starts like a formula.
        private static string Text(string value) =>
            Quote(value.Length > 0 && "=+-@\t\r\n".Contains(value[0]) ? "'" + value : value);

        private static string Quote(string value) =>
            value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }
}
