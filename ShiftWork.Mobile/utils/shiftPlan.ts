/** A shift as the planning screens hold it. Day and times are the wall clock of the site, as text. */
export interface PlanShift {
  scheduleId?: number;
  personId: number;
  locationId: number;
  areaId: number;
  day: string;
  start: string;
  end: string;
  status?: string;
  /** Longer than a day: the web makes these, and they are changed there. */
  multiDay?: boolean;
}

/** Schedules carry the wall clock of the site written as UTC, so day and time are the text itself. */
const text = (date: Date | string) => (typeof date === 'string' ? date : date.toISOString());

export function toPlan(s: any): PlanShift {
  return {
    scheduleId: s.scheduleId,
    personId: s.personId,
    locationId: s.locationId ?? s.location?.locationId,
    areaId: s.areaId ?? s.area?.areaId ?? 0,
    day: text(s.startDate).slice(0, 10),
    start: text(s.startDate).slice(11, 16),
    end: text(s.endDate).slice(11, 16),
    status: (s.status ?? '').toLowerCase(),
    ...(Date.parse(text(s.endDate)) - Date.parse(text(s.startDate)) > 86_400_000 && { multiDay: true }),
  };
}

export const shiftDay = (day: string, by: number) => new Date(Date.parse(`${day}T00:00:00Z`) + by * 86_400_000).toISOString().slice(0, 10);

export const startsAt = (p: PlanShift) => `${p.day}T${p.start}:00Z`;
export const endsAt = (p: PlanShift) => `${p.end <= p.start ? shiftDay(p.day, 1) : p.day}T${p.end}:00Z`;

export const draftOf = (p: PlanShift) => ({
  scheduleId: p.scheduleId, personId: p.personId, locationId: p.locationId, start: startsAt(p), end: endsAt(p),
});

export function usualHours(history: PlanShift[], locationId: number): { start: string; end: string } {
  const here = history.filter((p) => p.locationId === locationId && p.status !== 'void');
  const pool = here.length ? here : history.filter((p) => p.status !== 'void');
  const seen = new Map<string, number>();
  let best = '07:00|15:00';
  let times = 0;
  for (const p of pool) {
    const key = `${p.start}|${p.end}`;
    const count = (seen.get(key) ?? 0) + 1;
    seen.set(key, count);
    if (count > times) [best, times] = [key, count];
  }
  const [start, end] = best.split('|');
  return { start, end };
}

/** Last week's shifts on the same weekdays of the next one, leaving alone who already has something that day. */
export function copyWeek(last: PlanShift[], next: PlanShift[]): PlanShift[] {
  const taken = new Set(next.filter((p) => p.status !== 'void').map((p) => `${p.personId}|${p.day}`));
  return last
    .filter((p) => p.status !== 'void' && p.status !== 'unpublished' && !p.multiDay)
    .map(({ scheduleId, status, ...p }) => ({ ...p, day: shiftDay(p.day, 7) }))
    .filter((p) => !taken.has(`${p.personId}|${p.day}`))
    .sort((a, b) => a.day.localeCompare(b.day) || a.locationId - b.locationId || a.personId - b.personId);
}
