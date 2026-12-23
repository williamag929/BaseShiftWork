import { apiClient } from './api-client';
import { scheduleService } from './schedule.service';
import { draftOf, endsAt, startsAt, type PlanShift } from '../utils/shiftPlan';

export interface Conflict { code: string; blocking: boolean; hours?: number | null; limit?: number | null; name?: string | null; date?: string | null }
export interface ShiftCheck { scheduleId?: number | null; personId: number; start: string; conflicts: Conflict[] }
export interface Candidate { personId: number; name: string; weekHours: number; workedHere: boolean; conflicts: Conflict[] }

/** What the person accepted and whether the people concerned are told. */
export interface SaveOptions { acceptWarnings?: boolean; tell?: boolean }

const base = (companyId: string) => `/api/companies/${companyId}`;
const query = ({ acceptWarnings = false, tell = true }: SaveOptions) => ({ params: { acceptWarnings, tell } });

export const planningService = {
  check(companyId: string, shifts: PlanShift[]) {
    return apiClient.post<{ tellsPeople: boolean; publishesOnSave: boolean; shifts: ShiftCheck[] }>(`${base(companyId)}/shift-checks`, { shifts: shifts.map(draftOf) });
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

  /** Reads the schedule again first: the update replaces every field. */
  async update(companyId: string, scheduleId: number, change: Partial<PlanShift> & { publish?: boolean }, options: SaveOptions = {}) {
    const saved: any = await scheduleService.getScheduleById(companyId, scheduleId);
    const { publish, ...shift } = change;
    // Published or removed by somebody else meanwhile: nothing to do.
    if (publish && (saved.status ?? '').toLowerCase() !== 'unpublished') return;
    const moved = shift.day !== undefined && shift.start !== undefined && shift.end !== undefined;
    return apiClient.put(`${base(companyId)}/schedules/${scheduleId}`, {
      ...saved,
      ...(shift.personId !== undefined && { personId: shift.personId }),
      // An area belongs to its site, so another site leaves it behind.
      ...(shift.locationId !== undefined && shift.locationId !== saved.locationId && { locationId: shift.locationId, areaId: 0 }),
      ...(moved && { startDate: startsAt(shift as PlanShift), endDate: endsAt(shift as PlanShift) }),
      ...(publish && { status: 'published' }),
    }, query(options));
  },

  remove(companyId: string, scheduleId: number, options: SaveOptions = {}) {
    return apiClient.delete(`${base(companyId)}/schedules/${scheduleId}`, query(options));
  },
};
