using System;
using System.Collections.Generic;

namespace ShiftWork.Api.DTOs
{
    /// <param name="Status">approved, waiting, working, fix or not_paid.</param>
    /// <param name="Issue">missing-clock-out, missing-clock-in or auto-clock-out.</param>
    public record MyDayDto(DateOnly Day, string Status, decimal Worked, decimal Regular, decimal Overtime,
        int BreakMinutes, bool BreakAutoDeducted, string? Issue);

    /// <summary>Hours after breaks. Worked = Approved + Waiting = Regular + Overtime; days not to be paid are in none of them.</summary>
    public record MyPeriodDto(DateOnly Start, DateOnly End, decimal Worked, decimal Approved, decimal Waiting,
        decimal Regular, decimal Overtime, IReadOnlyList<MyDayDto> Days);

    public record MyHoursDto(string? EmployeeNumber, MyPeriodDto Week, MyPeriodDto Current, MyPeriodDto Previous);
}
