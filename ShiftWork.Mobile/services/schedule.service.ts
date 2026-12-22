import { apiClient } from './api-client';
import type {
  ScheduleDto,
  ScheduleShiftDto,
  ScheduleSearchParams,
  PagedResult,
} from '../types/api';

/** The search answers the site as an object, without its number beside the schedule. */
const fromSearch = (found: any): ScheduleShiftDto => ({
  ...found,
  locationId: found.locationId ?? found.location?.locationId,
  locationName: found.location?.name,
  notes: found.notes ?? found.description,
});

export const scheduleService = {
  /** Everybody's schedules between two days. */
  async getTeamSchedules(companyId: string, startDate: string, endDate: string, locationId?: number): Promise<ScheduleShiftDto[]> {
    try {
      return (await this.searchSchedules(companyId, { startDate, endDate, locationId })).map(fromSearch);
    } catch (err: any) {
      if (err?.statusCode === 404) return [];
      throw err;
    }
  },

  /** Reads the schedule again first: the update replaces every field, and the search leaves some out. */
  async publish(companyId: string, scheduleId: number): Promise<void> {
    const schedule = await this.getScheduleById(companyId, scheduleId);
    if ((schedule.status ?? '').toLowerCase() !== 'unpublished') return;
    await apiClient.put(`/api/companies/${companyId}/schedules/${scheduleId}`, { ...schedule, status: 'published' });
  },

  /**
   * Get all schedules for a company
   */
  async getSchedules(companyId: string): Promise<ScheduleDto[]> {
    return apiClient.get<ScheduleDto[]>(`/api/companies/${companyId}/schedules`);
  },

  /**
   * Get schedule by ID
   */
  async getScheduleById(companyId: string, scheduleId: number): Promise<ScheduleDto> {
    return apiClient.get<ScheduleDto>(`/api/companies/${companyId}/schedules/${scheduleId}`);
  },

  /**
   * Search schedules with filters
   */
  async searchSchedules(
    companyId: string,
    params: ScheduleSearchParams
  ): Promise<ScheduleDto[]> {
    return apiClient.get<ScheduleDto[]>(`/api/companies/${companyId}/schedules/search`, {
      params,
    });
  },

  /**
   * Get schedule shifts for a company
   */
  async getScheduleShifts(companyId: string): Promise<ScheduleShiftDto[]> {
    try {
      return await apiClient.get<ScheduleShiftDto[]>(`/api/companies/${companyId}/scheduleshifts`);
    } catch (err: any) {
      // Treat 404 (no shifts) as empty result instead of error
      if (err?.statusCode === 404) {
        return [];
      }
      throw err;
    }
  },

  /**
   * Get schedule shifts for a company with pagination and filters
   */
  async getScheduleShiftsPaged(
    companyId: string,
    params: {
      startDate?: string;
      endDate?: string;
      page?: number;
      pageSize?: number;
      personId?: number;
      locationId?: number;
      areaId?: number;
    }
  ): Promise<PagedResult<ScheduleShiftDto>> {
    return apiClient.get<PagedResult<ScheduleShiftDto>>(
      `/api/companies/${companyId}/scheduleshifts/paged`,
      { params }
    );
  },

  /**
   * Get schedule shift by ID
   */
  async getScheduleShiftById(
    companyId: string,
    shiftId: number
  ): Promise<ScheduleShiftDto> {
    return apiClient.get<ScheduleShiftDto>(
      `/api/companies/${companyId}/scheduleshifts/${shiftId}`
    );
  },

  /**
   * Update a schedule shift
   */
  async updateScheduleShift(
    companyId: string,
    shift: ScheduleShiftDto
  ): Promise<ScheduleShiftDto> {
    return apiClient.put<ScheduleShiftDto>(
      `/api/companies/${companyId}/scheduleshifts/${shift.scheduleShiftId}`,
      shift
    );
  },

  /**
   * Get shifts for a specific person in a date range
   */
  async getPersonShifts(
    companyId: string,
    personId: number,
    startDate: string,
    endDate: string
  ): Promise<ScheduleShiftDto[]> {
    // Prefer server-side filtering to ensure parity with kiosk
    try {
      const results = await this.searchSchedules(companyId, {
        personId,
        startDate,
        endDate,
      } as any);
      return (results ?? []).map(fromSearch);
    } catch (err: any) {
      if (err?.statusCode === 404) {
        return [];
      }
      // Fallback to client-side filter if search endpoint unavailable
      const allShifts = await this.getScheduleShifts(companyId);
      const start = new Date(startDate);
      const end = new Date(endDate);
      return allShifts.filter(
        (shift) =>
          shift.personId === personId &&
          new Date(shift.startDate as unknown as string) >= start &&
          new Date(shift.startDate as unknown as string) <= end
      );
    }
  },
};
