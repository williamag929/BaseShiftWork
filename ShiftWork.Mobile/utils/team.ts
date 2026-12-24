import type { DayHours, ScheduleShiftDto } from '@/types/api';
import { isDraft } from '@/utils/shift.utils';

export interface TeamDay { day: string; drafts: ScheduleShiftDto[]; sites: { name: string; people: number[] }[] }

/** Schedules carry the wall clock of the site written as UTC, so the day is the text itself. */
const dayOf = (date: Date | string) => (typeof date === 'string' ? date : date.toISOString()).slice(0, 10);

export function teamWeek(shifts: ScheduleShiftDto[]): TeamDay[] {
  const days = new Map<string, TeamDay>();
  const sorted = [...shifts].sort((a, b) => dayOf(a.startDate).localeCompare(dayOf(b.startDate)) || (a.locationName ?? '').localeCompare(b.locationName ?? '') || a.personId - b.personId);
  for (const s of sorted) {
    const day = dayOf(s.startDate);
    if (!days.has(day)) days.set(day, { day, drafts: [], sites: [] });
    const d = days.get(day)!;
    if (isDraft(s)) d.drafts.push(s);
    const name = s.locationName ?? '';
    let site = d.sites.find((x) => x.name === name);
    if (!site) d.sites.push((site = { name, people: [] }));
    if (!site.people.includes(s.personId)) site.people.push(s.personId);
  }
  return [...days.values()];
}

/** Person-days with nothing unusual, ready for one tap. An approval covers the whole day, so one odd row holds the day back. */
export function hoursToApprove(rows: DayHours[], me: number | null): { ready: DayHours[]; odd: DayHours[]; toReview: number; working: DayHours[]; mine: DayHours[]; both: DayHours[] } {
  const days = new Map<string, DayHours[]>();
  for (const r of rows) {
    const key = `${r.personId}|${r.day.slice(0, 10)}`;
    days.set(key, [...(days.get(key) ?? []), r]);
  }
  const ready: DayHours[] = [];
  const odd: DayHours[] = [];
  const working: DayHours[] = [];
  // One's own days that wait for somebody else.
  const mine: DayHours[] = [];
  // Days that also cover a site the reader cannot reach: nothing to open or approve here.
  const both: DayHours[] = [];
  for (const group of days.values()) {
    const [first] = group;
    const totalHours = group.reduce((sum, r) => sum + r.totalHours, 0);
    // The server says whether one's own day is for somebody else; unless it says "self", it is.
    const another = first.ownApproval === 'another' || (first.personId === me && first.ownApproval !== 'self');
    if (group.some((r) => r.needsBothSites)) {
      if (group.some((r) => r.status === 'shifted' || r.issue || r.changedAfterApproval)) both.push({ ...first, totalHours });
      continue;
    }
    // Still at work is not something wrong: it can't be approved yet, and there is nothing to correct.
    if (group.some((r) => r.issue === 'open')) { if (!another) working.push({ ...first, totalHours }); continue; }
    const unusual = group.find((r) => r.issue || r.changedAfterApproval);
    // One's own hours can still be corrected, so a day that is wrong stays with the others.
    if (unusual) odd.push({ ...unusual, totalHours });
    else if (totalHours > 0 && group.every((r) => r.status === 'shifted')) (another ? mine : ready).push({ ...first, totalHours });
  }
  return { ready, odd, toReview: odd.length, working, mine, both };
}
