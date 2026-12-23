import { useQuery } from '@tanstack/react-query';
import { useAccess } from '@/hooks/useAccess';
import { planningService, type Candidate, type Conflict } from '@/services/planning.service';
import { scheduleService } from '@/services/schedule.service';
import { useAuthStore } from '@/store/authStore';
import { useModeStore } from '@/store/modeStore';
import { localDay } from '@/utils/date.utils';
import { addDays, dayOfWeek, startOfWeek } from '@/utils/hours';
import { copyWeek, shiftDay, startsAt, toPlan, type PlanShift } from '@/utils/shiftPlan';

/** Cards at a time: the next ones show once these are decided. */
const MOST_TO_COVER = 3;

export interface Cover { shift: PlanShift; conflicts: Conflict[]; candidate?: Candidate; tellsNew: boolean; tellsChanges: boolean }
export interface NextWeek { week: string; count: number; troubled: number[] }

export const uncovers = (conflicts: Conflict[]) => conflicts.some((c) => c.code === 'away' || c.code === 'inactive');

/** What the assistant has ready about shifts. It only reads: nothing is written or sent until the person taps. */
export function useProposals() {
  const { companyId } = useAuthStore();
  const { can } = useAccess();
  const assisted = useModeStore((m) => m.mode) === 'assistant';
  const today = localDay();

  const cover = useQuery({
    // Under "plan-history", so that writing a shift reads it again.
    queryKey: ['plan-history', companyId, 'cover', today],
    enabled: !!companyId && assisted && can('schedules.update'),
    staleTime: 20_000,
    queryFn: async (): Promise<Cover[]> => {
      const now = new Date();
      const soon = `${today}T${String(now.getHours()).padStart(2, '0')}:${String(now.getMinutes()).padStart(2, '0')}:00Z`;
      const until = localDay(addDays(now, 8));
      const coming = (await scheduleService.getTeamSchedules(companyId, today, until)).map(toPlan)
        .filter((p) => (p.status === 'published' || p.status === 'locked') && !p.multiDay && p.day < until && startsAt(p) > soon)
        .sort((a, b) => startsAt(a).localeCompare(startsAt(b)));
      if (!coming.length) return [];
      const checked = await planningService.check(companyId, coming);
      const open = coming.map((shift, i) => ({ shift, conflicts: checked.shifts[i]?.conflicts ?? [] })).filter((x) => uncovers(x.conflicts));
      return Promise.all(open.slice(0, MOST_TO_COVER).map(async (x) => ({
        ...x,
        candidate: (await planningService.candidates(companyId, x.shift)).find((c) => !c.conflicts.length),
        tellsNew: checked.tellsNew, tellsChanges: checked.tellsChanges,
      })));
    },
  });

  const nextWeek = useQuery({
    queryKey: ['plan-history', companyId, 'next-week', today],
    enabled: !!companyId && assisted && can('schedules.create'),
    staleTime: 20_000,
    queryFn: async (): Promise<NextWeek | null> => {
      const firstDay = (await planningService.planning(companyId).catch(() => null))?.firstDayOfWeek;
      const now = new Date(`${today}T12:00:00`);
      // Late in the week, the same moment the Team screen turns to the next one.
      if (dayOfWeek(now, firstDay) < 4) return null;
      const week = localDay(addDays(startOfWeek(now, firstDay), 7));
      const found = (await scheduleService.getTeamSchedules(companyId, shiftDay(week, -7), shiftDay(week, 7))).map(toPlan);
      const next = found.filter((p) => p.day >= week && p.day < shiftDay(week, 7));
      if (next.some((p) => p.status !== 'void')) return null;
      const proposed = copyWeek(found.filter((p) => p.day >= shiftDay(week, -7) && p.day < week), next);
      if (!proposed.length) return null;
      const checked = await planningService.check(companyId, proposed);
      const troubled = proposed.filter((_, i) => checked.shifts[i]?.conflicts.some((c) => c.blocking || c.code === 'away' || c.code === 'inactive'));
      return { week, count: proposed.length, troubled: [...new Set(troubled.map((p) => p.personId))] };
    },
  });

  return {
    covers: assisted ? cover.data ?? [] : [],
    nextWeek: assisted ? nextWeek.data ?? null : null,
    loading: cover.isLoading || nextWeek.isLoading,
  };
}
