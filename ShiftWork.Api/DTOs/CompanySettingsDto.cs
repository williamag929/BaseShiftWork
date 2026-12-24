using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace ShiftWork.Api.DTOs;

public class CompanySettingsDto
{
    public int SettingsId { get; set; }
    public string CompanyId { get; set; }

    // ==================== Time & Regional Settings ====================
    public string DefaultTimeZone { get; set; }
    public string DefaultLanguage { get; set; }
    public string FirstDayOfWeek { get; set; }
    public string DateFormat { get; set; }
    public string TimeFormat { get; set; }
    public string CurrencySymbol { get; set; }

    // ==================== Pay & Overtime Settings ====================
    public decimal MinimumHourlyRate { get; set; }
    public decimal RegularOvertimePercentage { get; set; }
    public decimal NightShiftOvertimePercentage { get; set; }
    public decimal HolidayOvertimePercentage { get; set; }
    public decimal WeekendOvertimePercentage { get; set; }
    public TimeSpan NightShiftStartTime { get; set; }
    public TimeSpan NightShiftEndTime { get; set; }
    [Range(0, 24)]
    public decimal DailyOvertimeThreshold { get; set; }
    [Range(0, 168)]
    public decimal WeeklyOvertimeThreshold { get; set; }

    // ==================== PTO/Leave Settings ====================
    public decimal DefaultPtoAccrualRate { get; set; }
    public decimal? MaximumPtoBalance { get; set; }
    public bool PtoRolloverAllowed { get; set; }
    public decimal? MaximumPtoRollover { get; set; }
    public decimal SickLeaveAccrualRate { get; set; }
    public decimal? SickLeaveMaximumBalance { get; set; }
    public bool RequireManagerApprovalForPto { get; set; }
    public int MinimumNoticeDaysForPto { get; set; }

    // ==================== Scheduling Settings ====================
    public bool AutoApproveShifts { get; set; }
    public bool AllowEmployeeShiftSwaps { get; set; }
    public bool RequireManagerApprovalForSwaps { get; set; }
    public int? MaximumConsecutiveWorkDays { get; set; }
    public decimal? MinimumHoursBetweenShifts { get; set; }
    public decimal? MaximumDailyHours { get; set; }
    public decimal? MaximumWeeklyHours { get; set; }
    public bool AllowOverlappingShifts { get; set; }

    // ==================== Clock-In/Out Settings ====================
    public int GracePeriodLateClockIn { get; set; }
    public int AutoClockOutAfter { get; set; }
    public bool RequireGeoLocationForClockIn { get; set; }
    public int GeoFenceRadius { get; set; }
    public int AllowEarlyClockIn { get; set; }
    public bool RequireBreakClocks { get; set; }
    public int MinimumBreakDuration { get; set; }
    /// <summary>Null means "leave as it is", so clients that predate this field cannot reset it to 0.</summary>
    [Range(0, 120)]
    public int? AutoDeductBreakMinutes { get; set; }
    /// <summary>Taken once a day, from the longest shift, and not from each shift. Null = leave as it is.</summary>
    public bool? AutoDeductBreakOnceADay { get; set; }
    /// <summary>Taken only from a day, or shift, longer than this. 0 = always. Null = leave as it is.</summary>
    [Range(0, 24)]
    public decimal? AutoDeductBreakMinHours { get; set; }
    /// <summary>The first day a change applies to. Null = the next pay period. Only read.</summary>
    public DateOnly? AutoDeductBreakFrom { get; set; }
    /// <summary>Only sent: when the rule above starts and which days a change may take.</summary>
    public BreakRuleDatesDto? BreakRule { get; set; }
    /// <summary>Time off types that go in the payroll file. Null = leave as it is.</summary>
    public List<string>? PaidTimeOffTypes { get; set; }

    // ==================== Notification Settings ====================
    public bool EmailNotificationsEnabled { get; set; }
    public bool SmsNotificationsEnabled { get; set; }
    public bool PushNotificationsEnabled { get; set; }
    public bool NotifyOnShiftAssignment { get; set; }
    public bool NotifyOnShiftChanges { get; set; }
    public bool NotifyOnTimeOffApproval { get; set; }
    public bool NotifyOnReplacementRequest { get; set; }
    /// <summary>Null means "leave it as it is".</summary>
    [Range(0, 120)]
    public int? ClockReminderMinutes { get; set; }
    public int ReminderHoursBeforeShift { get; set; }

    // ==================== System Settings ====================
    public int FiscalYearStartMonth { get; set; }
    public string PayrollPeriod { get; set; }
    public DateOnly? PayPeriodStart { get; set; }
    public string EmployeeIdPrefix { get; set; }
    public bool RequireTwoFactorAuth { get; set; }
    public int SessionTimeout { get; set; }
    public int PasswordExpirationDays { get; set; }
    public int MinimumPasswordLength { get; set; }

    // ==================== Kiosk Settings ====================
    public bool KioskModeEnabled { get; set; }
    public int KioskPinLength { get; set; }
    public bool RequirePhotoOnClockIn { get; set; }
    public bool ShowEmployeePhotosOnKiosk { get; set; }
    public int KioskTimeout { get; set; }
    public bool AllowQuestionResponsesOnClockIn { get; set; }
    
    /// <summary>
    /// Plain text password - only used for setting, never returned in GET requests
    /// </summary>
    public string? KioskAdminPassword { get; set; }

    public bool KioskAdminPasswordSet { get; set; }
}

public record BreakRuleDto(int Minutes, bool OnceADay, decimal MinHours);

/// <param name="From">Null when the rule has applied from the start.</param>
/// <param name="Today">The rule in force today, which differs while a change is still to come.</param>
public record BreakRuleDatesDto(DateOnly? From, DateOnly Earliest, DateOnly Suggested, BreakRuleDto Today);
