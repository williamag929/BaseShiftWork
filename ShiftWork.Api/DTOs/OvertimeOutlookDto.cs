using System;
using System.Collections.Generic;

namespace ShiftWork.Api.DTOs
{
    /// <param name="WorkedHours">This week so far, counting the shift in progress.</param>
    /// <param name="PlannedHours">Still planned until the end of the week.</param>
    public record OvertimeOutlookPersonDto(int PersonId, string Name, double WorkedHours, double PlannedHours, double OvertimeHours, double ExpectedOvertimeHours);

    /// <summary>A limit of 0 means the company has none.</summary>
    public record OvertimeOutlookDto(DateOnly WeekStart, DateOnly WeekEnd, decimal WeeklyLimitHours, decimal DailyLimitHours, IReadOnlyList<OvertimeOutlookPersonDto> People);
}
