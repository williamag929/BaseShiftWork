import { useCallback, useRef, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useFocusEffect } from 'expo-router';
import { locationService } from '@/services/location.service';
import { peopleService } from '@/services/people.service';
import { planningService } from '@/services/planning.service';
import { scheduleService } from '@/services/schedule.service';
import { useAuthStore } from '@/store/authStore';
import { shiftDay, toPlan } from '@/utils/shiftPlan';

/** The shifts from four weeks before a day to two after it: what proposals are made from. */
export function useShiftHistory(day: string) {
  const { companyId } = useAuthStore();
  return useQuery({
    queryKey: ['plan-history', companyId, day],
    enabled: !!companyId,
    queryFn: async () => (await scheduleService.getTeamSchedules(companyId, shiftDay(day, -28), shiftDay(day, 14))).map(toPlan),
  });
}

export function useSites() {
  const { companyId } = useAuthStore();
  return useQuery({
    queryKey: ['sites', companyId], enabled: !!companyId,
    queryFn: async () => (await locationService.getLocations(companyId)).filter((l) => l.status?.toLowerCase() !== 'inactive'),
  });
}

export function useWorkers() {
  const { companyId } = useAuthStore();
  return useQuery({
    queryKey: ['workers', companyId], enabled: !!companyId,
    queryFn: async () => (await peopleService.getPeople(companyId) as { personId: number; name: string; status?: string }[])
      .filter((p) => !p.status || p.status.toLowerCase() === 'active')
      .sort((a, b) => a.name.localeCompare(b.name)),
  });
}

export function useSeatRules() {
  const { companyId } = useAuthStore();
  return useQuery({ queryKey: ['seat-rules', companyId], enabled: !!companyId, queryFn: () => planningService.seatRules(companyId) });
}

/** How this company plans. Until it answers, or if it cannot, the week starts on Sunday. */
export function usePlanningRules() {
  const { companyId } = useAuthStore();
  return useQuery({ queryKey: ['shift-planning', companyId], enabled: !!companyId, queryFn: () => planningService.planning(companyId) });
}

/** A second press before the first is done does nothing. */
export function useOnce() {
  const running = useRef(false);
  const [busy, setBusy] = useState(false);
  const once = async (work: () => Promise<void>) => {
    if (running.current) return;
    running.current = true;
    setBusy(true);
    try { await work(); } finally { running.current = false; setBusy(false); }
  };
  return [busy, once] as const;
}

/** Counts the times a screen was left, so that it can start afresh: screens stay alive behind the others. */
export function useVisit() {
  const [visit, setVisit] = useState(0);
  useFocusEffect(useCallback(() => () => setVisit((n) => n + 1), []));
  return visit;
}

/** Everything that shows shifts reads again after one is written. */
export function useShiftsChanged() {
  const client = useQueryClient();
  return () => Promise.all(['team-week', 'plan-history', 'shift-checks', 'shift-candidates', 'shift-offer-answers', 'shift-offers-waiting'].map((key) => client.invalidateQueries({ queryKey: [key] })));
}
