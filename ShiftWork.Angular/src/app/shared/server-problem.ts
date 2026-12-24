import { hoursText } from './numbers';

/** What each of the server's problem codes means to the person, in the page's language. */
function say(code: string): string | null {
  const [name, raw] = code.split(':');
  // The server writes "40.00"; the page writes its own numbers.
  const value = raw === undefined || isNaN(Number(raw)) ? raw : hoursText(Number(raw), $localize.locale ?? 'en-US');
  switch (name) {
    case 'overlap': return $localize`:@@problem.overlap:This shift overlaps another one.`;
    case 'min_rest': return $localize`:@@problem.min_rest:There must be at least ${value}:hours: hours between shifts.`;
    case 'max_daily': return $localize`:@@problem.max_daily:It goes over ${value}:hours: hours in the day.`;
    case 'max_weekly': return $localize`:@@problem.max_weekly:It goes over ${value}:hours: hours in the week.`;
    case 'max_consecutive': return $localize`:@@problem.max_consecutive:It goes over ${value}:days: work days in a row.`;
    case 'shift_not_found': return $localize`:@@problem.shift_not_found:That shift is no longer there. Reload the page.`;
    case 'shift_cancelled': return $localize`:@@problem.shift_cancelled:This shift was cancelled.`;
    case 'shift_ended': return $localize`:@@problem.shift_ended:This shift has already ended.`;
    case 'already_covered': return $localize`:@@problem.already_covered:Somebody already covers this shift.`;
    case 'shift_changed': return $localize`:@@overview.yes_changed:The shift changed. Nothing was saved: look at it again.`;
    case 'ask_manager': return $localize`:@@problem.ask_manager:You can't take this shift. Ask your manager.`;
    case 'publish_first': return $localize`:@@replacement.save_first:Save and publish the shift first, then offer it.`;
    case 'person_not_found': return $localize`:@@problem.person_not_found:That person is no longer there. Reload the page.`;
    case 'person_inactive': return $localize`:@@problem.person_inactive:This person is not active.`;
    case 'already_has_shift': return $localize`:@@problem.already_has_shift:This person already has this shift.`;
    case 'person_time_off': return $localize`:@@problem.person_time_off:This person has approved time off.`;
    case 'time_off_overlap':
    case 'time_off_taken': return $localize`:@@problem.time_off_taken:There is already approved time off on those days.`;
    case 'dates_backwards': return $localize`:@@problem.dates_backwards:The last day is before the first day. Change the dates.`;
    case 'times_backwards': return $localize`:@@problem.times_backwards:The end time is before the start time. Change the times.`;
    case 'request_not_found': return $localize`:@@problem.request_not_found:That request is no longer there. Reload the page.`;
    case 'request_closed':
    case 'already_decided': return $localize`:@@problem.already_decided:Somebody already answered this request. Reload the page.`;
    case 'not_saved': return $localize`:@@problem.not_saved:It wasn't saved. Try again.`;
    case 'time_off_own_only': return $localize`:@@schedule_grid.time_off_own_only:You can ask for time off only for yourself. Somebody who approves time off can ask for others.`;
    case 'time_off_cancel_own': return $localize`:@@problem.time_off_cancel_own:Only somebody who approves time off can cancel another person's request.`;
    case 'not_linked': return $localize`:@@problem.not_linked:Your account is not linked to this company. Ask an administrator.`;
    case 'report_not_found': return $localize`:@@problem.report_not_found:That report is no longer there. Reload the page.`;
    case 'report_approved': return $localize`:@@problem.report_approved:This report is already approved.`;
    case 'report_changed': return $localize`:@@problem.report_changed:Somebody else changed this report. Open it again.`;
    case 'invite_needs_email': return $localize`:@@people.invite_needs_email:Add an email first: the invitation goes there.`;
    case 'more_access': return $localize`:@@problem.more_access:You can't invite or reset somebody with more access than you.`;
    case 'role_more_access': return $localize`:@@problem.role_more_access:You can't give a role with more access than yours.`;
    case 'email_more_access': return $localize`:@@problem.email_more_access:That email belongs to somebody with more access than you.`;
    case 'invite_not_accepted': return $localize`:@@problem.invite_not_accepted:This person must accept the invitation before getting a role.`;
    case 'punch_recorded': return $localize`:@@problem.punch_recorded:That time is already recorded.`;
    case 'own_hours': return $localize`:@@problem.own_hours:Somebody else has to approve your own hours.`;
    case 'punches_unfinished': return $localize`:@@problem.punches_unfinished:Finish the clock-in and clock-out first.`;
    default: return null;
  }
}

function codesOf(error: unknown): string[] {
  const headers = (error as { headers?: { get?: (name: string) => string | null } } | undefined)?.headers;
  return headers?.get?.('X-Problem-Codes')?.split(',') ?? [];
}

/** True when the server said why in words this app knows how to say. */
export const namesProblem = (error: unknown): boolean => codesOf(error).some((code) => say(code) !== null);

/** The server's reasons in the page's language, or what the screen says when it has none it knows. */
export function serverProblem(error: unknown, fallback: string): string {
  const said = [...new Set(codesOf(error).map(say).filter((line): line is string => line !== null))];
  return said.length ? said.join('\n') : fallback;
}

/** One line per warning the server sent, named where it can be. */
export function problemLines(error: unknown, warnings: string[]): string {
  const codes = codesOf(error);
  const general = $localize`:@@problem.rule:It goes against a company rule.`;
  return [...new Set(warnings.map((_, i) => say(codes[i] ?? '?') ?? general))].join('\n');
}
