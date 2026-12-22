import type { ScheduleShiftDto } from '@/types/api';

/** The search answers with schedules, which have no scheduleShiftId. Joined by it, only the last one was left. */
export const shiftKey = (s: ScheduleShiftDto): string => (s.scheduleShiftId ? `shift-${s.scheduleShiftId}` : `schedule-${s.scheduleId}`);

/** The only status the web saves before publishing. Any other one is a shift people can count on. */
export const isDraft = (shift: { status?: string }): boolean => (shift.status ?? '').toLowerCase() === 'unpublished';

/** Schedules carry the wall clock of the site written as UTC, so a day starts at midnight UTC whatever the phone says. */
export const siteMidnight = (day: string): string => `${day}T00:00:00Z`;

/** Both sides as wall clock: the schedule's, and the one on this phone. */
export const hasStarted = (shift: ScheduleShiftDto, now = new Date()): boolean =>
  new Date(shift.startDate).getTime() <= Date.UTC(now.getFullYear(), now.getMonth(), now.getDate(), now.getHours(), now.getMinutes());
