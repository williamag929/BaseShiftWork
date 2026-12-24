using System;
using System.Collections.Generic;

namespace ShiftWork.Api.DTOs
{
    public class PayrollRowDto
    {
        public int PersonId { get; set; }
        public string EmployeeNumber { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        /// <summary>Null in the totals shape.</summary>
        public DateOnly? Date { get; set; }
        public string Site { get; set; } = "";
        public string CostCode { get; set; } = "";
        public string CostCodeName { get; set; } = "";
        public decimal RegularHours { get; set; }
        public decimal OvertimeHours { get; set; }
        public decimal TimeOffHours { get; set; }
        public string TimeOffType { get; set; } = "";
        public string ApprovedBy { get; set; } = "";
    }

    /// <param name="Reason">waiting, changed, open, missing-clock-out or missing-clock-in.</param>
    public record PayrollLeftOutDto(int PersonId, string PersonName, DateOnly Day, string Reason);

    /// <param name="Reason">unpaid, pay-unknown or hours-unknown.</param>
    public record PayrollTimeOffDto(int PersonId, string PersonName, DateOnly From, DateOnly To, string Type, string Reason);

    public record PayrollPersonDto(int PersonId, string PersonName);

    /// <summary>The rows of the payroll file and what was left out of it. Nothing here blocks the download.</summary>
    public class PayrollExportDto
    {
        public DateOnly From { get; set; }
        public DateOnly To { get; set; }
        /// <summary>day or totals.</summary>
        public string Shape { get; set; } = "day";
        public string FileName { get; set; } = "";
        public List<PayrollRowDto> Rows { get; set; } = new();
        public int People { get; set; }
        public decimal RegularHours { get; set; }
        public decimal OvertimeHours { get; set; }
        public decimal TimeOffHours { get; set; }
        public List<PayrollLeftOutDto> LeftOut { get; set; } = new();
        /// <summary>Days marked as not to be paid.</summary>
        public int AvoidedDays { get; set; }
        public decimal AvoidedHours { get; set; }
        public List<PayrollTimeOffDto> TimeOffNotIncluded { get; set; } = new();
        public List<PayrollPersonDto> WithoutEmployeeNumber { get; set; } = new();
        public decimal HoursWithoutCostCode { get; set; }
        /// <summary>One site was asked for, or the reader is limited to some.</summary>
        public bool Partial { get; set; }
        /// <summary>The reader may not see other people's time off, so it is not here.</summary>
        public bool TimeOffHidden { get; set; }
        /// <summary>A day left out comes before hours in the file in the same work week.</summary>
        public bool OvertimeMayChange { get; set; }
        /// <summary>Approved before approvals kept the hours, so a later change can't be seen.</summary>
        public int ApprovedWithoutHours { get; set; }
        public int WorkedOnTimeOff { get; set; }
        public int SamplePeopleLeftOut { get; set; }
        public bool PeriodNotOver { get; set; }
    }
}
