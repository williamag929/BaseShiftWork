using System;

namespace ShiftWork.Api.DTOs
{
    public class ScheduleShiftSummaryDto
    {
        public DateTime Day { get; set; }
        public int PersonId { get; set; }
        public string PersonName { get; set; }
        public int LocationId { get; set; }
        public string LocationName { get; set; }
        public int AreaId { get; set; }
        public string AreaName { get; set; }
        /// <summary>First clock-in and last clock-out; null when that punch is missing.</summary>
        public DateTime? MinStartTime { get; set; }
        public DateTime? MaxEndTime { get; set; }
        public double BreakTime { get; set; }
        public double TotalHours { get; set; }
        /// <summary>RegularHours + OvertimeHours = TotalHours. The week counts every site, whatever was asked for.</summary>
        public double RegularHours { get; set; }
        public double OvertimeHours { get; set; }
        public bool BreakAutoDeducted { get; set; }
        public int ShiftCount { get; set; }
        /// <summary>The day was also worked at a site the reader is not assigned to: they cannot approve or correct it.</summary>
        public bool NeedsBothSites { get; set; }

        /// <summary>null, open, missing-clock-out, missing-clock-in or auto-clock-out.</summary>
        public string? Issue { get; set; }

        // Payroll approval status for this person-day summary
        // Values: not_shifted, shifted, approved, avoid
        public string Status { get; set; } = "shifted";
        public int? ApprovedBy { get; set; }
        public DateTime? ApprovedAt { get; set; }
        /// <summary>Approved by the person who worked it, because nobody else could.</summary>
        public bool ApprovedByThemselves { get; set; }
        /// <summary>Set on the viewer's own days: "another" must approve it, or "self" may.</summary>
        public string? OwnApproval { get; set; }

        /// <summary>The day was approved, but its punches changed since, so it needs approval again.</summary>
        public bool ChangedAfterApproval { get; set; }

        /// <summary>Someone corrected the clock times of this day.</summary>
        public bool Corrected { get; set; }

        /// <summary>Approved before approvals kept the hours, so a later change can't be detected.</summary>
        public bool ApprovedWithoutHours { get; set; }
    }

    public record PayPeriodsDto(ShiftWork.Api.Services.PayPeriod Current, ShiftWork.Api.Services.PayPeriod Previous,
        decimal WeeklyLimitHours, decimal DailyLimitHours);
}
