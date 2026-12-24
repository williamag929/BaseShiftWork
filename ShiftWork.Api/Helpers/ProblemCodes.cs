using System.Text.RegularExpressions;

namespace ShiftWork.Api.Helpers;

/// <summary>
/// The stable code of each message a person meets. Clients translate by code; the English text stays as it was,
/// for clients that only know the text.
/// </summary>
public static class ProblemCodes
{
    private static readonly Dictionary<string, string> Exact = new()
    {
        ["This shift overlaps with an existing shift"] = "overlap",
        ["Shift not found."] = "shift_not_found",
        ["The shift no longer exists."] = "shift_not_found",
        ["This shift was cancelled."] = "shift_cancelled",
        ["This shift has already ended."] = "shift_ended",
        ["This shift has already ended, so a replacement can't be asked for."] = "shift_ended",
        ["This shift was already covered."] = "already_covered",
        ["The shift changed. Look at it again."] = "shift_changed",
        ["You can't take this shift. Ask your manager."] = "ask_manager",
        ["Publish the shift before offering it."] = "publish_first",
        ["Person not found."] = "person_not_found",
        ["Person not found in this company."] = "person_not_found",
        ["This person isn't active."] = "person_inactive",
        ["This person already has this shift."] = "already_has_shift",
        ["This person has approved time off."] = "person_time_off",
        ["This time off request overlaps with an existing approved request."] = "time_off_overlap",
        ["This person already has approved time off on those days."] = "time_off_taken",
        ["The last day is before the first day."] = "dates_backwards",
        ["The end time is before the start time."] = "times_backwards",
        ["Time off request not found."] = "request_not_found",
        ["Replacement request not found."] = "request_not_found",
        ["Someone else already decided this request."] = "already_decided",
        ["Someone else already changed this request."] = "already_decided",
        ["The decision wasn't saved. Try again."] = "not_saved",
        ["The change wasn't saved. Try again."] = "not_saved",
        ["Only who decides time off can ask for somebody else."] = "time_off_own_only",
        ["Only who decides time off can cancel somebody else's request."] = "time_off_cancel_own",
        ["Your account is not linked to this company."] = "not_linked",
        ["Daily report not found."] = "report_not_found",
        ["This report is already approved."] = "report_approved",
        ["Someone else changed this report. Open it again."] = "report_changed",
        ["Only photos and notes can be added."] = "photos_and_notes_only",
        ["The note is empty."] = "note_empty",
        ["Employee must have an email address to receive app invite."] = "invite_needs_email",
        ["You can't invite or reset someone with more access than yours."] = "more_access",
        ["You can't give a role with more access than yours."] = "role_more_access",
        ["This email belongs to someone with more access than you."] = "email_more_access",
        ["This person has not accepted their invitation yet. They must log in before a role can be assigned."] = "invite_not_accepted",
        ["This punch is already recorded."] = "punch_recorded",
        ["Someone else has to approve your own hours."] = "own_hours",
        ["Finish the clock-in and clock-out first."] = "punches_unfinished",
    };

    private static readonly (Regex Text, string Code)[] WithValue =
    {
        (new(@"^Requires at least (\d+(?:\.\d+)?) hours between shifts$"), "min_rest"),
        (new(@"^Would exceed maximum daily hours of (\d+(?:\.\d+)?)$"), "max_daily"),
        (new(@"^Would exceed maximum weekly hours of (\d+(?:\.\d+)?)$"), "max_weekly"),
        (new(@"^Would exceed maximum consecutive work days of (\d+)$"), "max_consecutive"),
    };

    private static readonly Regex Closed = new(@"^Request is (already \w+|\w+, not Approved\.)$");

    public static string? Of(string text)
    {
        if (Exact.TryGetValue(text, out var code)) return code;
        foreach (var (pattern, name) in WithValue)
        {
            var match = pattern.Match(text);
            if (match.Success) return $"{name}:{match.Groups[1].Value}";
        }
        return Closed.IsMatch(text) ? "request_closed" : null;
    }
}
