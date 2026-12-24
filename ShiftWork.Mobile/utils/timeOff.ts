import { formatTimeRange, localDay } from '@/utils/date.utils';
import { requestDay } from '@/utils/hours';
import type { TimeOffRequest } from '@/services/time-off-request.service';

/** Approved time off as calendar days; `from` and `to` are wall-clock minutes when only some hours are off. */
export interface Leave { type: string; start: string; end: string; from?: number; to?: number }

const minutes = (time: string) => { const [h, m] = time.split(':').map(Number); return h * 60 + m; };

export function toLeave(r: TimeOffRequest): Leave {
  const days = { type: r.type, start: localDay(requestDay(r.startDate)), end: localDay(requestDay(r.endDate)) };
  return r.isPartialDay && r.partialStartTime && r.partialEndTime ? { ...days, from: minutes(r.partialStartTime), to: minutes(r.partialEndTime) } : days;
}

export const leaveOn = (leaves: Leave[], day: string) => leaves.filter((l) => l.start <= day && day <= l.end);

export interface ShiftOff {
  /** Nothing of the shift is left to work. */
  full: boolean;
  hours: number;
  leave?: Leave;
}

const DAY = 24 * 60;

/**
 * How much of a shift the leave covers. Shift times are the wall clock of the site written as UTC.
 * A night shift also meets the leave of the day it ends on.
 */
export function offOf(shift: { startDate: Date | string; endDate: Date | string }, leaves: Leave[]): ShiftOff {
  const start = new Date(shift.startDate);
  const length = (new Date(shift.endDate).getTime() - start.getTime()) / 60_000;
  const begins = start.getUTCHours() * 60 + start.getUTCMinutes();
  const dayAfter = (days: number) => new Date(start.getTime() + days * DAY * 60_000).toISOString().slice(0, 10);
  const found = leaveOn(leaves, dayAfter(0));
  const whole = found.find((l) => l.from === undefined);
  if (whole) return { full: true, hours: length / 60, leave: whole };

  // In minutes from the midnight before the shift.
  const covered = [
    ...found.map((leave) => ({ leave, from: leave.from!, to: leave.to!, after: false })),
    ...(begins + length > DAY ? leaveOn(leaves, dayAfter(1)) : []).map((leave) => ({ leave, from: DAY + (leave.from ?? 0), to: DAY + (leave.to ?? DAY), after: true })),
  ].map((x) => ({ ...x, begin: Math.max(begins, x.from), end: Math.min(begins + length, x.to) })).filter((x) => x.end > x.begin);
  const minutes = covered.reduce((sum, x) => sum + x.end - x.begin, 0);
  const first = covered[0];
  // Of the next day only what the shift reaches is said.
  const leave = first && (first.after ? { ...first.leave, from: first.begin % DAY, to: first.end % DAY } : first.leave);
  return { full: length > 0 && minutes >= length, hours: minutes / 60, leave };
}

const hm = (at: number) => `${String(Math.floor(at / 60)).padStart(2, '0')}:${String(at % 60).padStart(2, '0')}`;
export const offHours = (t: (key: string, vars?: any) => string, leave: Leave) => t('schedule.off_hours', { range: formatTimeRange(hm(leave.from!), hm(leave.to!)) });
