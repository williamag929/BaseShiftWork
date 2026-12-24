/**
 * Centralised React Query hooks and mutations for ShiftWork data.
 *
 * Query key conventions:
 *   ['shiftEvents', companyId, personId]
 *   ['scheduleShifts', companyId, personId, start, end]
 *   ['timeOffRequests', companyId, personId]
 *   ['locationName', companyId, locationId]
 *   ['locationDetails', companyId, locationId]
 *   ['nfcTagLinks', companyId]
 *   ['dashboard', companyId, personId]   ← wide query used by useDashboardData
 */

import { useMemo } from 'react';
import { useQueries, useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import * as Haptics from 'expo-haptics';
import { shiftEventService, dbService } from '@/services';
import { scheduleService } from '@/services/schedule.service';
import { locationService } from '@/services/location.service';
import { timeOffRequestService } from '@/services/time-off-request.service';
import { nfcPunchService } from '@/services/nfc-punch.service';
import { companySettingsService } from '@/services/company-settings.service';
import { getQuickLocation } from '@/utils';
import { newestFirst, rememberPunch } from '@/hooks/punchCache';
import { useWaitingPunches } from '@/hooks/useWaitingPunches';
import { keepPhoto, punchNow, sentEvent } from '@/services/punch-outbox';
import type { PunchAnswer } from '@/services/punch-outbox.service';
import * as Device from 'expo-device';
import type { ShiftEventDto, ScheduleShiftDto } from '@/types/api';
import type { TimeOffRequest } from '@/services/time-off-request.service';

// ---------------------------------------------------------------------------
// Key helpers
// ---------------------------------------------------------------------------
export const shiftEventsKey = (companyId: string, personId: number) =>
  ['shiftEvents', companyId, personId] as const;

export const scheduleShiftsKey = (companyId: string, personId: number, start: string, end: string) =>
  ['scheduleShifts', companyId, personId, start, end] as const;

export const timeOffRequestsKey = (companyId: string, personId: number) =>
  ['timeOffRequests', companyId, personId] as const;

export const locationNameKey = (companyId: string, locationId: string | number) =>
  ['locationName', companyId, locationId] as const;

export const companyTimeZoneKey = (companyId: string) =>
  ['company-settings', companyId] as const;

// ---------------------------------------------------------------------------
// Shift events — supports offline fallback via SQLite
// ---------------------------------------------------------------------------
const DAYS_OFF = ['timeoff', 'sick'];

export function useShiftEvents(companyId?: string | null, personId?: number | null) {
  const client = useQueryClient();
  const key = shiftEventsKey(companyId ?? '', personId ?? 0);
  const { data: fromPhone } = useQuery({ queryKey: [...key, 'fromPhone'], queryFn: () => false, enabled: false, initialData: false });
  const query = useQuery({
    queryKey: key,
    queryFn: async (): Promise<ShiftEventDto[]> => {
      try {
        const data = await shiftEventService.getPersonShiftEvents(companyId!, personId!);
        try { await dbService.upsertShiftEvents(data); } catch { /* silent */ }
        client.setQueryData([...key, 'fromPhone'], false);
        return [...data].sort(
          (a, b) => new Date(b.eventDate).getTime() - new Date(a.eventDate).getTime(),
        );
      } catch {
        // Network failure → fall back to SQLite
        const cached = await dbService.getRecentEvents(personId!, 20);
        client.setQueryData([...key, 'fromPhone'], true);
        return [...cached].sort(
          (a, b) => new Date(b.eventDate).getTime() - new Date(a.eventDate).getTime(),
        );
      }
    },
    enabled: !!companyId && !!personId,
    staleTime: 30_000,
    retry: 1,
  });
  const kept = useWaitingPunches(companyId, personId);
  // What waits on the phone happened too: it decides whether the person is on the clock.
  const data = useMemo(() => {
    const waiting = kept.filter((p) => p.status === 'pending');
    // The server files an approved day off among the punches; taken for one, it would end the shift on this screen.
    const punches = query.data?.filter((e) => !DAYS_OFF.includes(e.eventType?.toLowerCase() ?? ''));
    if (!waiting.length) return punches;
    return newestFirst([
      ...waiting.map((p) => ({
        eventLogId: p.eventLogId, eventDate: p.eventDate, eventType: p.eventType,
        companyId: p.companyId, personId: p.personId, locationId: p.locationId, pending: true,
      }) as unknown as ShiftEventDto),
      ...(punches ?? []).filter((e) => !waiting.some((p) => p.eventLogId === e.eventLogId)),
    ]);
  }, [query.data, kept]);
  return { ...query, data, fromPhone };
}

// ---------------------------------------------------------------------------
// Schedule shifts query
// ---------------------------------------------------------------------------
export function useScheduleShifts(
  companyId?: string | null,
  personId?: number | null,
  start?: string,
  end?: string,
) {
  return useQuery({
    queryKey: scheduleShiftsKey(companyId ?? '', personId ?? 0, start ?? '', end ?? ''),
    queryFn: (): Promise<ScheduleShiftDto[]> =>
      scheduleService.getPersonShifts(companyId!, personId!, start!, end!),
    enabled: !!companyId && !!personId && !!start && !!end,
    staleTime: 30_000,
    retry: 1,
  });
}

// ---------------------------------------------------------------------------
// Time-off requests (pending + upcoming, deduplicated)
// ---------------------------------------------------------------------------
export function useTimeOffRequests(companyId?: string | null, personId?: number | null) {
  return useQuery({
    queryKey: timeOffRequestsKey(companyId ?? '', personId ?? 0),
    queryFn: async (): Promise<TimeOffRequest[]> => {
      const [pending, upcoming] = await Promise.all([
        timeOffRequestService.getPendingTimeOff(companyId!, personId!),
        timeOffRequestService.getUpcomingTimeOff(companyId!, personId!),
      ]);
      const combined = [...pending, ...upcoming];
      const unique = combined.filter((item, idx, self) =>
        idx === self.findIndex((t) => t.timeOffRequestId === item.timeOffRequestId),
      );
      return unique.sort(
        (a, b) => new Date(a.startDate).getTime() - new Date(b.startDate).getTime(),
      );
    },
    enabled: !!companyId && !!personId,
    staleTime: 60_000,
    retry: 1,
  });
}

// ---------------------------------------------------------------------------
// Location name (dependent query)
// ---------------------------------------------------------------------------
export function useLocationName(companyId?: string | null, locationId?: string | number | null) {
  return useQuery({
    queryKey: locationNameKey(companyId ?? '', locationId ?? ''),
    queryFn: async (): Promise<string | null> => {
      const loc = await locationService.getLocationById(companyId!, Number(locationId!));
      return loc?.name ?? null;
    },
    enabled: !!companyId && !!locationId,
    staleTime: 5 * 60_000,
  });
}

/** Site names by id, for lists that only know the number of the site. */
export function useLocationNames(companyId: string | null | undefined, locationIds: number[]): Record<number, string> {
  const ids = [...new Set(locationIds.filter(Boolean))];
  return useQueries({
    queries: ids.map((id) => ({
      queryKey: locationNameKey(companyId ?? '', id),
      queryFn: async (): Promise<string | null> => (await locationService.getLocationById(companyId!, id))?.name ?? null,
      enabled: !!companyId,
      staleTime: 5 * 60_000,
    })),
    combine: (results) => Object.fromEntries(results.flatMap((r, i) => (r.data ? [[ids[i], r.data]] : []))),
  });
}

export const locationDetailsKey = (companyId: string, locationId: string | number) =>
  ['locationDetails', companyId, String(locationId)] as const;

/** Full location (incl. requireNfc / nfcTagKey) for today's shift site. */
export function useLocationDetails(companyId?: string | null, locationId?: string | number | null) {
  return useQuery({
    queryKey: locationDetailsKey(companyId ?? '', locationId ?? ''),
    queryFn: () => locationService.getLocationById(companyId!, Number(locationId!)),
    enabled: !!companyId && !!locationId,
    staleTime: 5 * 60_000,
  });
}

export const nfcTagLinksKey = (companyId: string) => ['nfcTagLinks', companyId] as const;

/** Managers only: a 403 (not an error to retry) means the user can't write tags. */
export function useNfcTagLinks(companyId?: string | null) {
  return useQuery({
    queryKey: nfcTagLinksKey(companyId ?? ''),
    queryFn: () => nfcPunchService.getTagLinks(companyId!),
    enabled: !!companyId,
    retry: false,
    staleTime: 60_000,
  });
}

// ---------------------------------------------------------------------------
// Company timezone (from settings, cached 5 min)
// ---------------------------------------------------------------------------
export function useCompanyTimeZone(companyId?: string | null): string | null {
  const { data } = useQuery({
    queryKey: companyTimeZoneKey(companyId ?? ''),
    queryFn: () => companySettingsService.getSettings(companyId!),
    enabled: !!companyId,
    staleTime: 5 * 60_000,
  });
  return data?.defaultTimeZone ?? null;
}

// ---------------------------------------------------------------------------
// Clock-in / Clock-out mutation
// ---------------------------------------------------------------------------
export interface ClockMutationPayload {
  companyId: string;
  personId: number;
  isClockedIn: boolean;
  photoUri?: string | null;
  /** Today's scheduled job site, if any — forwarded so the API can geofence-check this event. */
  locationId?: number;
  answers?: PunchAnswer[];
}

export function useClockMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    // Without signal the punch is written down, so it must not wait for a connection to run.
    networkMode: 'always',
    mutationFn: async ({ companyId, personId, isClockedIn, photoUri, locationId, answers }: ClockMutationPayload) => {
      // The time of the tap, taken before anything that can be slow.
      const eventDate = new Date().toISOString();
      const eventType = isClockedIn ? 'clockout' as const : 'clockin' as const;
      const geoLocation = await getQuickLocation();
      const { entry, outcome } = await punchNow({
        companyId, personId, kind: 'button', eventType, eventDate, locationId, answers,
        geoLocation: geoLocation ?? undefined,
        photoUri: photoUri ? keepPhoto(photoUri) : undefined,
        device: Device.modelName || 'mobile-device',
      });
      if (outcome.status === 'refused') throw outcome.error;
      if (outcome.status === 'sent') await rememberPunch(queryClient, companyId, personId, sentEvent(entry, outcome.result));
      return { status: outcome.status, eventType };
    },
    onSuccess: (_result, vars) => {
      // Also invalidate the wide dashboard query
      queryClient.invalidateQueries({ queryKey: ['dashboard', vars.companyId, vars.personId] });
      Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success);
    },
    onError: () => {
      Haptics.notificationAsync(Haptics.NotificationFeedbackType.Error);
    },
  });
}
