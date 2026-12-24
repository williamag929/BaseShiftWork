using System;
using System.Collections.Generic;

namespace ShiftWork.Api.DTOs
{
    /// <summary>A shift as it would be saved. Times are wall-clock digits; ScheduleId is null for one not saved yet.</summary>
    public sealed record ShiftDraftDto(int? ScheduleId, int PersonId, int LocationId, DateTime Start, DateTime End);

    public sealed record ShiftCheckRequest(List<ShiftDraftDto> Shifts);

    /// <summary>A blocking conflict cannot be saved; the others the person may accept.</summary>
    public sealed record ShiftConflictDto(string Code, bool Blocking, decimal? Hours = null, decimal? Limit = null, string? Name = null, DateTime? Date = null);

    public sealed record ShiftCheckDto(int? ScheduleId, int PersonId, DateTime Start, List<ShiftConflictDto> Conflicts);

    /// <param name="TellsNew">Whether somebody who gets a shift is notified.</param>
    /// <param name="TellsChanges">Whether somebody whose shift moves or goes is notified.</param>
    /// <param name="PublishesOnSave">Whether a saved shift is published at once, with no draft in between.</param>
    public sealed record ShiftCheckResponse(bool TellsNew, bool TellsChanges, bool PublishesOnSave, List<ShiftCheckDto> Shifts);

    public sealed record ShiftPlanningDto(string FirstDayOfWeek, bool TellsNew, bool TellsChanges, bool PublishesOnSave);

    public sealed record ShiftCandidateDto(int PersonId, string Name, decimal WeekHours, bool WorkedHere, List<ShiftConflictDto> Conflicts);

    public sealed record SeatRuleDto(int LocationId, bool FixedSeats);

    public sealed record SeatRuleRequest(bool FixedSeats);
}
