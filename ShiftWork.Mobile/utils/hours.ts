import type { ShiftEventDto } from '@/types/api';

/** How many days of its week are before this one, for a company whose week starts on Sunday or on Monday. */
export const dayOfWeek = (date: Date, firstDay = 'Sunday') => (date.getDay() + (firstDay.toLowerCase() === 'monday' ? 6 : 0)) % 7;
export const startOfWeek = (date: Date, firstDay?: string) => new Date(date.getFullYear(), date.getMonth(), date.getDate() - dayOfWeek(date, firstDay));
export const addDays = (date: Date, days: number) => new Date(date.getFullYear(), date.getMonth(), date.getDate() + days);

/** Hours between punches. An open clock-in counts only until "now", when it is given. */
export function workedHours(events: ShiftEventDto[], from: Date, to: Date, now?: Date): number {
  let total = 0;
  let open: number | null = null;
  const inside = events
    .map((e) => ({ type: e.eventType as string, at: new Date(e.eventDate).getTime() }))
    .filter((e) => e.at >= from.getTime() && e.at < to.getTime())
    .sort((a, b) => a.at - b.at);
  for (const e of inside) {
    if (e.type === 'clockin') open = e.at;
    else if (e.type === 'clockout' && open !== null) { total += e.at - open; open = null; }
  }
  if (open !== null && now) total += Math.max(0, now.getTime() - open);
  return Math.round(total / 36_000) / 100;
}

/** The web saves a day as midnight UTC and older phones as an instant; the server reads both, and so does this. */
export function requestDay(value: string): Date {
  const date = new Date(value);
  if (date.getTime() % 86_400_000 !== 0) return new Date(date.getFullYear(), date.getMonth(), date.getDate());
  return new Date(date.getUTCFullYear(), date.getUTCMonth(), date.getUTCDate());
}
