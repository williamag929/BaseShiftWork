import type { ShiftEventDto } from '@/types/api';

export const startOfWeek = (date: Date) => new Date(date.getFullYear(), date.getMonth(), date.getDate() - date.getDay());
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
