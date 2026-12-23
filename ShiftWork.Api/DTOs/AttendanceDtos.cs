using System;
using System.Collections.Generic;

namespace ShiftWork.Api.DTOs
{
    /// <param name="Since">When the shift started (clock-in missing) or ended (clock-out missing).</param>
    /// <param name="Planned">False for someone still clocked in without a planned shift; Since is then their clock-in.</param>
    /// <param name="HasPhone">Whether reminders can reach them.</param>
    public record MissingPunchDto(int PersonId, string Name, string? PhoneNumber, int? LocationId, string? LocationName,
        DateTime Since, bool Planned, bool HasPhone, DateTime? RemindedAt);

    /// <param name="RemindersOn">False when the company turned the reminders off, so nobody is being told.</param>
    public record AttendanceNowDto(IReadOnlyList<MissingPunchDto> NotArrived, IReadOnlyList<MissingPunchDto> NotOut, bool RemindersOn);
}
