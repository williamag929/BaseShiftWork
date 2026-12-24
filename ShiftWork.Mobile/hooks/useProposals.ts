import { useCallback, useRef, useState } from 'react';
import AsyncStorage from '@react-native-async-storage/async-storage';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { useFocusEffect } from 'expo-router';
import { mySitesQuery, plansAt, useAccess } from '@/hooks/useAccess';
import { useCompanyTimeZone } from '@/hooks/queries';
import { useSites } from '@/hooks/usePlanning';
import { planningService, type Candidate, type Conflict } from '@/services/planning.service';
import { scheduleService } from '@/services/schedule.service';
import { shiftOfferService, type ShiftOfferAnswer } from '@/services/shift-offer.service';
import { useAuthStore } from '@/store/authStore';
import { useModeStore } from '@/store/modeStore';
import { localDay } from '@/utils/date.utils';
import { addDays, dayOfWeek, startOfWeek } from '@/utils/hours';
import { copyWeek, draftOf, shiftDay, startsAt, toPlan, type PlanShift } from '@/utils/shiftPlan';

export interface Cover {
  shift: PlanShift; conflicts: Conflict[]; candidate?: Candidate; tellsNew: boolean; tellsChanges: boolean;
  /** Nobody has been looked for yet. */
  pending: boolean;
  /** Looking for somebody failed. */
  unread: boolean;
  /** Who was already asked about this shift and what each one said. */
  answers?: ShiftOfferAnswer[];
}
export interface NextWeek { week: string; count: number; troubled: number[] }

export const uncovers = (conflicts: Conflict[]) => conflicts.some((c) => c.code === 'away' || c.code === 'inactive');

const closedKey = (companyId: string, week: string) => `week_closed:${companyId}:${week}`;

/** The day and time it is at a site, written as shifts are. Without a zone this phone knows, its own clock. */
function wallClock(zone: string | null | undefined, now = new Date()): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  if (zone) {
    try {
      const at = Object.fromEntries(new Intl.DateTimeFormat('en-US', {
        timeZone: zone, hourCycle: 'h23', year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit',
      }).formatToParts(now).map((p) => [p.type, p.value]));
      return `${at.year}-${at.month}-${at.day}T${at.hour}:${at.minute}:00Z`;
    } catch { /* not a zone this phone knows */ }
  }
  return `${localDay(now)}T${pad(now.getHours())}:${pad(now.getMinutes())}:00Z`;
}

/** Counts the returns to the screen: what was checked is checked again once per visit. */
function useReturns() {
  const [returns, setReturns] = useState(0);
  const first = useRef(true);
  useFocusEffect(useCallback(() => {
    if (first.current) first.current = false;
    else setReturns((n) => n + 1);
  }, []));
  return returns;
}

/**
 * What the assistant has ready about shifts. It only reads: nothing is written or sent until the person taps.
 * `later` are the cards put aside; without it, the screen shows no proposals and nothing is read.
 */
export function useProposals(later?: string[]) {
  const { companyId, personId } = useAuthStore();
  const { can } = useAccess();
  const client = useQueryClient();
  const assisted = useModeStore((m) => m.mode) === 'assistant' && !!later;
  const today = localDay();
  const visit = useReturns();
  const { data: sites } = useSites();
  const companyZone = useCompanyTimeZone(companyId);

  // Kept until the shifts themselves or the visit change: a push or a write elsewhere must not check again.
  const once = <T,>(key: unknown[], queryFn: () => Promise<T>) =>
    client.ensureQueryData({ queryKey: ['cover-check', companyId, visit, ...key], queryFn });

  // Asked before the shifts are checked: the server refuses the whole check for one site that is not theirs.
  const planned = async () => plansAt(await client.fetchQuery({ ...mySitesQuery(companyId, personId), staleTime: 60_000 }).catch(() => null));

  const cover = useQuery({
    // Under "plan-history", so that writing a shift reads the shifts again.
    queryKey: ['plan-history', companyId, 'cover', today, visit],
    enabled: !!companyId && assisted && can('schedules.update'),
    staleTime: 20_000,
    placeholderData: keepPreviousData,
    queryFn: async () => {
      // From yesterday: a site can be a day behind the phone.
      const from = shiftDay(today, -1);
      const until = shiftDay(today, 8);
      const mine = await planned();
      const coming = (await scheduleService.getTeamSchedules(companyId, from, until)).map(toPlan)
        .filter((p) => mine(p) && (p.status === 'published' || p.status === 'locked') && !p.multiDay && p.day >= from && p.day < until)
        .sort((a, b) => startsAt(a).localeCompare(startsAt(b)));
      if (!coming.length) return [];
      const checked = await once(coming.map((p) => [p.scheduleId, draftOf(p)]), () => planningService.check(companyId, coming));
      return coming.map((shift, i) => ({ shift, conflicts: checked.shifts[i]?.conflicts ?? [], tellsNew: checked.tellsNew, tellsChanges: checked.tellsChanges }))
        .filter((x) => uncovers(x.conflicts));
    },
  });

  const open = (assisted ? cover.data ?? [] : []).filter((x) =>
    startsAt(x.shift) > wallClock(sites?.find((s) => s.locationId === x.shift.locationId)?.timeZone ?? companyZone));
  // People are looked for only for the card on screen: in a large company each search is a heavy call.
  const shown = open.find((x) => !later?.includes(`cover-${x.shift.scheduleId}`));
  const search = useQuery({
    queryKey: ['cover-candidates', companyId, visit, shown ? draftOf(shown.shift) : null],
    enabled: !!shown,
    queryFn: () => once(['candidates', draftOf(shown!.shift)], () => planningService.candidates(companyId, shown!.shift)),
  });

  const answers = useQuery({
    queryKey: ['shift-offer-answers', companyId, shown?.shift.scheduleId],
    enabled: !!shown && can('replacement-requests.read'),
    staleTime: 0,
    queryFn: () => shiftOfferService.forShift(companyId, shown!.shift.scheduleId!),
  });

  const nextWeek = useQuery({
    queryKey: ['plan-history', companyId, 'next-week', today],
    enabled: !!companyId && assisted && can('schedules.create'),
    staleTime: 20_000,
    queryFn: async (): Promise<NextWeek | null> => {
      // Without the company's first day of the week, which week is next would be a guess.
      const { firstDayOfWeek } = await planningService.planning(companyId);
      const now = new Date(`${today}T12:00:00`);
      // Late in the week, the same moment the Team screen turns to the next one.
      if (dayOfWeek(now, firstDayOfWeek) < 4) return null;
      const week = localDay(addDays(startOfWeek(now, firstDayOfWeek), 7));
      if (await AsyncStorage.getItem(closedKey(companyId, week))) return null;
      const found = (await scheduleService.getTeamSchedules(companyId, shiftDay(week, -7), shiftDay(week, 7))).map(toPlan);
      const mine = await planned();
      const next = found.filter((p) => p.day >= week && p.day < shiftDay(week, 7));
      if (next.some((p) => mine(p) && p.status !== 'void')) return null;
      // All of next week still counts for what not to repeat.
      const proposed = copyWeek(found.filter((p) => mine(p) && p.day >= shiftDay(week, -7) && p.day < week), next);
      if (!proposed.length) return null;
      const checked = await planningService.check(companyId, proposed);
      const troubled = proposed.filter((_, i) => checked.shifts[i]?.conflicts.some((c) => c.blocking || c.code === 'away' || c.code === 'inactive'));
      return { week, count: proposed.length, troubled: [...new Set(troubled.map((p) => p.personId))] };
    },
  });

  const closeWeek = async (week: string) => {
    await AsyncStorage.setItem(closedKey(companyId, week), '1');
    await client.invalidateQueries({ queryKey: ['plan-history', companyId, 'next-week'] });
  };

  return {
    covers: open.map((x): Cover => {
      const mine = x === shown;
      return {
        ...x,
        candidate: mine ? search.data?.find((c) => !c.conflicts.length
          && !answers.data?.offers.some((o) => o.personId === c.personId && o.answer === 'declined')) : undefined,
        pending: !mine || search.isPending,
        unread: mine && search.isError,
        answers: mine ? answers.data?.offers : undefined,
      };
    }),
    nextWeek: assisted ? nextWeek.data ?? null : null,
    closeWeek,
    loading: cover.isLoading || nextWeek.isLoading,
    failed: assisted && (cover.isError || nextWeek.isError),
  };
}
