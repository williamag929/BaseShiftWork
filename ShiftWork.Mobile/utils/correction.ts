import type { ScheduleShiftDto } from '@/types/api';
import { isDraft } from '@/utils/shift.utils';

export interface PunchNote { punch: 'clockin' | 'clockout'; clockCorrectedMinutes: number | null; arrivedLateHours: number | null }
/** Times are the wall clock of the site, HH:mm. Null is a punch that was not recorded. */
export interface DayShift {
  clockInId: string | null; clockOutId: string | null; locationId: number | null;
  start: string | null; end: string | null; breakMinutes: number | null;
  breakAutoDeducted?: boolean;
  /** The break shown is the company's rule, and other times could give another. */
  breakByRule?: boolean;
  /** What is in the box while it has a decimal mark. Never sent. */
  breakText?: string;
  /** The person typed the break, so the server keeps it. */
  breakTyped?: boolean; issue?: string | null; notes?: PunchNote[] | null;
}
export interface TimesheetDay {
  personId: number; personName: string; day: string; version: string;
  shifts: DayShift[]; corrections: { at: string; by: string; reason: string; before: string; after: string }[];
  ownApproval?: 'another' | 'self' | null;
}

const textOf = (date: Date | string) => (typeof date === 'string' ? date : date.toISOString());

const minutesOf = (hm: string) => Number(hm.slice(0, 2)) * 60 + Number(hm.slice(3, 5));

/** Minutes from clock-in to clock-out; a clock-out not after the clock-in is read as the next day. */
export const spanOf = (s: DayShift) => (s.start && s.end ? (minutesOf(s.end) - minutesOf(s.start) + 1440 - 1) % 1440 + 1 : null);

/** As on the server: more than this is not believed without a second yes. */
const MAX_PROPOSED = 16 * 60;
/** Less than this is more likely two taps than a shift. */
const MIN_PROPOSED = 60;

const goesPastMidnight = (p: ScheduleShiftDto) =>
  textOf(p.endDate).slice(0, 10) > textOf(p.startDate).slice(0, 10) || textOf(p.endDate).slice(11, 16) <= textOf(p.startDate).slice(11, 16);

/** The day with what the schedule says where something is missing or was set by the system. Null when it can't tell. */
export function propose(shifts: DayShift[], schedule: ScheduleShiftDto[], day: string): DayShift[] | null {
  const planned = schedule.filter((p) => !isDraft(p) && textOf(p.startDate).slice(0, 10) === day);
  // Somebody still working has nothing wrong yet, and their day is not over.
  if (shifts.some((s) => s.issue === 'open')) return null;
  let changed = false;
  const proposed: DayShift[] = [];
  for (const shift of shifts) {
    const auto = shift.issue === 'auto-clock-out';
    if (shift.start && shift.end && !auto) { proposed.push(shift); continue; }
    const here = planned.filter((p) => p.locationId === shift.locationId);
    const match = here.length === 1 ? here[0] : planned.length === 1 && shifts.length === 1 ? planned[0] : null;
    if (!match) return null;
    const start = shift.start ?? textOf(match.startDate).slice(11, 16);
    const end = shift.end && !auto ? shift.end : textOf(match.endDate).slice(11, 16);
    const filled = { ...shift, start, end };
    if (start !== shift.start || end !== shift.end) {
      if ((end <= start && !goesPastMidnight(match)) || spanOf(filled)! > MAX_PROPOSED || spanOf(filled)! < MIN_PROPOSED) return null;
      changed = true;
    }
    proposed.push(filled);
  }
  return changed ? proposed : null;
}

/** With other times the company's rule may take another break, so the one recorded is neither counted nor sent. */
export function underRule(loaded: DayShift[], shifts: DayShift[]): DayShift[] {
  const was = (s: DayShift) => loaded.find((b) => b.clockInId === s.clockInId && b.clockOutId === s.clockOutId);
  const changed = shifts.length !== loaded.length || shifts.some((s) => { const b = was(s); return !b || b.start !== s.start || b.end !== s.end; });
  return shifts.map((s) => {
    const b = was(s);
    if (!s.breakByRule || s.breakTyped || !b) return s;
    if (changed && s.breakMinutes === b.breakMinutes) return { ...s, breakMinutes: null };
    return !changed && s.breakMinutes === null ? { ...s, breakMinutes: b.breakMinutes } : s;
  });
}

export const toRequest = (shifts: DayShift[]) =>
  shifts.map(({ clockInId, clockOutId, locationId, start, end, breakMinutes, breakTyped }) =>
    ({ clockInId, clockOutId, locationId, start, end, breakMinutes, ...(breakTyped && { breakTyped }) }));

export const complete = (shifts: DayShift[]) => shifts.length > 0 && shifts.every((s) => !!s.start && !!s.end);
export const endsNextDay = (s: DayShift) => !!s.start && !!s.end && s.end <= s.start;
