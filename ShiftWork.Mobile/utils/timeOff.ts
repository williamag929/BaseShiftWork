import { formatTime, localDay } from '@/utils/date.utils';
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

/** How much of a shift the leave covers. Shift times are the wall clock of the site written as UTC. */
export function offOf(shift: { startDate: Date | string; endDate: Date | string }, leaves: Leave[]): ShiftOff {
  const start = new Date(shift.startDate);
  const length = (new Date(shift.endDate).getTime() - start.getTime()) / 60_000;
  const begins = start.getUTCHours() * 60 + start.getUTCMinutes();
  const found = leaveOn(leaves, start.toISOString().slice(0, 10));
  const whole = found.find((l) => l.from === undefined);
  if (whole) return { full: true, hours: length / 60, leave: whole };
  const covered = found.reduce((sum, l) => sum + Math.max(0, Math.min(begins + length, l.to!) - Math.max(begins, l.from!)), 0);
  return { full: length > 0 && covered >= length, hours: covered / 60, leave: covered > 0 ? found[0] : undefined };
}

const clock = (at: number) => formatTime(new Date(2000, 0, 1, Math.floor(at / 60), at % 60));
export const offHours = (t: (key: string, vars?: any) => string, leave: Leave) => t('schedule.off_hours', { from: clock(leave.from!), to: clock(leave.to!) });
