import { apiClient } from './api-client';
import { scheduleService } from './schedule.service';
import { draftOf, endsAt, startsAt, toPlan, type PlanShift } from '../utils/shiftPlan';

export interface Conflict { code: string; blocking: boolean; hours?: number | null; limit?: number | null; name?: string | null; date?: string | null }
export interface ShiftCheck { scheduleId?: number | null; personId: number; start: string; conflicts: Conflict[] }
export interface Planning { firstDayOfWeek: string; tellsNew: boolean; tellsChanges: boolean; publishesOnSave: boolean }
export interface CheckResult { tellsNew: boolean; tellsChanges: boolean; publishesOnSave: boolean; shifts: ShiftCheck[] }
export interface Candidate { personId: number; name: string; weekHours: number; workedHere: boolean; conflicts: Conflict[] }

/** What the person accepted and whether the people concerned are told. */
export interface SaveOptions { acceptWarnings?: boolean; tell?: boolean }

/** The server takes this many shifts in one check. */
const MOST_PER_CHECK = 200;

/** Positions of the shifts in calls the server takes. The shifts of one person are checked against each other, so they go together. */
function inCalls(shifts: PlanShift[]): number[][] {
  const byPerson = new Map<number, number[]>();
  shifts.forEach((s, i) => byPerson.set(s.personId, [...(byPerson.get(s.personId) ?? []), i]));
  const calls: number[][] = [[]];
  for (const own of byPerson.values()) {
    if (calls[calls.length - 1].length + own.length > MOST_PER_CHECK) calls.push([]);
    calls[calls.length - 1].push(...own);
  }
  return calls;
}

const base = (companyId: string) => `/api/companies/${companyId}`;
const query = ({ acceptWarnings = false, tell = true }: SaveOptions) => ({ params: { acceptWarnings, tell } });

export const planningService = {
  async check(companyId: string, shifts: PlanShift[]): Promise<CheckResult> {
    const calls = inCalls(shifts);
    const answers: CheckResult[] = [];
    for (const call of calls) {
      answers.push(await apiClient.post<CheckResult>(`${base(companyId)}/shift-checks`, { shifts: call.map((i) => draftOf(shifts[i])) }));
    }
    const found: ShiftCheck[] = new Array(shifts.length);
    calls.forEach((call, n) => call.forEach((i, at) => { found[i] = answers[n].shifts[at]; }));
    return { ...answers[0], shifts: found };
  },

  planning(companyId: string) {
    return apiClient.get<Planning>(`${base(companyId)}/shift-planning`);
  },

  candidates(companyId: string, shift: PlanShift) {
    return apiClient.post<Candidate[]>(`${base(companyId)}/shift-checks/candidates`, draftOf(shift));
  },

  seatRules(companyId: string) {
    return apiClient.get<{ locationId: number; fixedSeats: boolean }[]>(`${base(companyId)}/seat-rules`);
  },

  setSeatRule(companyId: string, locationId: number, fixedSeats: boolean) {
    return apiClient.put(`${base(companyId)}/seat-rules/${locationId}`, { fixedSeats });
  },

  create(companyId: string, shift: PlanShift, options: SaveOptions = {}) {
    return apiClient.post(`${base(companyId)}/schedules`, {
      name: 'Shift', companyId, personId: shift.personId, locationId: shift.locationId, areaId: shift.areaId,
      startDate: startsAt(shift), endDate: endsAt(shift), status: 'unpublished',
    }, query(options));
  },

  /**
   * The server replaces every field, so what is saved now is read again and only what was changed goes over it.
   * Publishing what was reviewed stops when the shift is no longer that one.
   */
  async update(
    companyId: string, scheduleId: number, change: Partial<PlanShift> & { publish?: boolean; reviewed?: PlanShift }, options: SaveOptions = {},
  ): Promise<'done' | 'skipped' | 'changed'> {
    const saved: any = await scheduleService.getScheduleById(companyId, scheduleId);
    const { publish, reviewed, ...shift } = change;
    // Published or removed by somebody else meanwhile: nothing to do.
    if (publish && (saved.status ?? '').toLowerCase() !== 'unpublished') return 'skipped';
    const now = saved.startDate ? toPlan(saved) : undefined;
    if (reviewed && now && (now.personId !== reviewed.personId || now.locationId !== reviewed.locationId
      || now.day !== reviewed.day || now.start !== reviewed.start || now.end !== reviewed.end
      // Voided or unpublished meanwhile.
      || (reviewed.status !== undefined && now.status !== reviewed.status))) return 'changed';
    const moved = shift.day !== undefined || shift.start !== undefined || shift.end !== undefined;
    const times = moved ? { ...now, ...shift } as PlanShift : null;
    await apiClient.put(`${base(companyId)}/schedules/${scheduleId}`, {
      ...saved,
      ...(shift.personId !== undefined && { personId: shift.personId }),
      // An area belongs to its site, so another site leaves it behind.
      ...(shift.locationId !== undefined && shift.locationId !== saved.locationId && { locationId: shift.locationId, areaId: 0 }),
      ...(times && { startDate: startsAt(times), endDate: endsAt(times) }),
      ...(publish && { status: 'published' }),
    }, query(options));
    return 'done';
  },

  /** Keeps the shift as cancelled: the way out for one that is over. */
  voidShift(companyId: string, scheduleId: number, { tell = true }: SaveOptions = {}) {
    return apiClient.post(`${base(companyId)}/schedules/${scheduleId}/void`, {}, { params: { tell } });
  },

  remove(companyId: string, scheduleId: number, options: SaveOptions = {}) {
    return apiClient.delete(`${base(companyId)}/schedules/${scheduleId}`, query(options));
  },
};
