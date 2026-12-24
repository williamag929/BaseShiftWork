using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace ShiftWork.Api.DTOs
{
    /// <param name="Start">Wall time at the site, HH:mm. Null when the clock-in was not recorded. The same for End.</param>
    /// <param name="BreakMinutes">Null until the shift has both times.</param>
    public record TimesheetShiftDto(Guid? ClockInId, Guid? ClockOutId, int? LocationId, string? Start, string? End,
        int? BreakMinutes, bool BreakAutoDeducted, int WorkedMinutes, string? Issue, IReadOnlyList<PunchNoteDto>? Notes = null, IReadOnlyList<PunchPhotoDto>? Photos = null,
        // The break shown is the company's rule, and other times could give another.
        bool BreakByRule = false);

    /// <summary>One punch of the shift and its photo, if one was taken. The link is signed as it is sent.</summary>
    /// <param name="Punch">"clockin" or "clockout".</param>
    public record PunchPhotoDto(string Punch, string? PhotoUrl, string? TakenAt = null);

    /// <summary>What happened to a punch from a device on its way in.</summary>
    /// <param name="Punch">"clockin" or "clockout".</param>
    /// <param name="ClockCorrectedMinutes">How far its time was moved because the phone's clock was wrong.</param>
    /// <param name="ArrivedLateHours">Whole hours between the tap and its arrival, when one or more.</param>
    public record PunchNoteDto(string Punch, int? ClockCorrectedMinutes, int? ArrivedLateHours);

    public record TimesheetCorrectionDto(DateTime At, string By, string Reason, string Before, string After);

    /// <param name="At">Wall time of the punch the answer was given at.</param>
    /// <param name="Question">Null when the question was deleted.</param>
    public record TimesheetAnswerDto(string? At, string? Question, string Answer, string? Type = null);

    /// <param name="Version">Sent back with a correction, so nobody overwrites times they have not seen.</param>
    public record TimesheetDayDto(int PersonId, string PersonName, DateOnly Day, string Version,
        IReadOnlyList<TimesheetShiftDto> Shifts, IReadOnlyList<TimesheetCorrectionDto> Corrections,
        IReadOnlyList<TimesheetAnswerDto> Answers, string? OwnApproval = null);

    /// <param name="BreakMinutes">Null = leave it to the company's rule.</param>
    /// <param name="BreakTyped">The person typed the break, so it is kept even when it is the number that was shown. Older apps do not say.</param>
    public record CorrectedShiftDto(Guid? ClockInId, Guid? ClockOutId, int? LocationId, string? Start, string? End, int? BreakMinutes,
        bool? BreakTyped = null);

    /// <param name="Shifts">Every shift the day should have. One that is left out is removed.</param>
    /// <param name="Confirmed">The person was asked about hours that look wrong and said they are right.</param>
    public record CorrectTimesheetDayRequest(string Version, [MaxLength(500)] string? Reason, List<CorrectedShiftDto>? Shifts, bool Confirmed = false);
}
