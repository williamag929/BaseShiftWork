import { useRef, useState } from 'react';
import { useRouter } from 'expo-router';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useAccess } from '@/hooks/useAccess';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { apiClient } from '@/services/api-client';
import { locationService } from '@/services/location.service';
import { scheduleService } from '@/services/schedule.service';
import { useAuthStore } from '@/store/authStore';
import { complete, propose, toRequest, type DayShift, type TimesheetDay } from '@/utils/correction';
import { localDay } from '@/utils/date.utils';
import { addDays, requestDay } from '@/utils/hours';

const REASONS = ['changed', 'times', 'future', 'overlap', 'break', 'location', 'reason', 'nothing', 'not_linked'];

/** One person's day as the web reads and saves it, with what the schedule would put where something is missing. */
export function useDayCorrection(personId: number, day: string) {
  const { t } = useTranslation();
  const toast = useToast();
  const router = useRouter();
  const client = useQueryClient();
  const { companyId } = useAuthStore();
  const { can } = useAccess();
  const allowed = can('shift-events.update') && can('schedule-shift-summaries.read');
  const canApprove = can('shift-summary-approvals.update');
  const url = `/api/companies/${companyId}/timesheet-days/${personId}/${day}`;

  const read = useQuery({
    queryKey: ['timesheet-day', companyId, personId, day],
    enabled: allowed,
    // Typing is not to be replaced by a refresh in the background.
    staleTime: Infinity,
    gcTime: 0,
    queryFn: async () => {
      const found = await apiClient.get<TimesheetDay>(url);
      const date = requestDay(`${day}T00:00:00Z`);
      const schedule = await scheduleService.getPersonShifts(companyId, personId, day, localDay(addDays(date, 1))).catch(() => []);
      return { day: found, proposed: propose(found.shifts, schedule, day) };
    },
  });
  const sites = useQuery({
    queryKey: ['sites', companyId],
    enabled: allowed,
    queryFn: () => locationService.getLocations(companyId),
  });

  const [busy, setBusy] = useState(false);
  const saving = useRef(false);
  const [problem, setProblem] = useState<string | null>(null);

  const save = async (shifts: DayShift[], reason: string, approve: boolean) => {
    const found = read.data?.day;
    if (saving.current || !found) return;
    const why = reason.trim();
    const missing = shifts.some((s) => !s.start && !s.end) || (approve && !complete(shifts)) ? 'times'
      : JSON.stringify(toRequest(shifts)) === JSON.stringify(toRequest(found.shifts)) ? 'nothing'
      : why.length < 3 ? 'reason' : null;
    if (missing) { setProblem(t(`correct.error_${missing}`)); return; }

    saving.current = true;
    setBusy(true);
    setProblem(null);
    try {
      try {
        await apiClient.put(url, { version: found.version, reason: why, shifts: toRequest(shifts) });
      } catch (e: any) {
        setProblem(t(e?.statusCode === 0 ? 'errors.network' : REASONS.includes(e?.code) ? `correct.error_${e.code}` : 'correct.error_save'));
        if (e?.code === 'changed') await read.refetch();
        return;
      }
      client.invalidateQueries({ queryKey: ['decisions-hours'] });
      if (approve) {
        try {
          await apiClient.put(`/api/companies/${companyId}/shiftsummaryapprovals`, { personId, day: `${day}T00:00:00Z`, status: 'approved' });
        } catch {
          await read.refetch();
          setProblem(t('correct.error_approve'));
          return;
        }
      }
      toast.success(t(approve ? 'correct.saved_approved' : 'correct.saved', { name: found.personName }));
      router.navigate({ pathname: '/(tabs)/approvals', params: { kind: 'hours' } } as any);
    } finally {
      saving.current = false;
      setBusy(false);
    }
  };

  return {
    allowed, canApprove, busy, problem, save,
    day: read.data?.day, proposed: read.data?.proposed, sites: sites.data ?? [],
    loading: read.isLoading, failed: read.isError, refetch: read.refetch,
  };
}
