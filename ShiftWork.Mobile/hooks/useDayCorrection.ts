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

/** The server saves these only after the person has said the hours are right. */
const DOUBTS = ['long', 'overnight'];
const REASONS = ['changed', 'times', 'future', 'overlap', 'break', 'location', 'reason', 'nothing', 'not_linked'];
const APPROVE_REFUSED = 'own_hours';

/** One person's day as the web reads and saves it, with what the schedule would put where something is missing. */
export function useDayCorrection(personId: number, day: string, changedAfterApproval = false) {
  const { t } = useTranslation();
  const toast = useToast();
  const router = useRouter();
  const client = useQueryClient();
  const { companyId } = useAuthStore();
  const { can } = useAccess();
  const allowed = can('shift-events.update') && can('schedule-shift-summaries.read');
  const approves = can('shift-summary-approvals.update');
  const url = `/api/companies/${companyId}/timesheet-days/${personId}/${day}`;

  const key = ['timesheet-day', companyId, personId, day];
  const read = useQuery({
    queryKey: key,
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
  // What went wrong, or what is being asked, belongs to the day it happened on.
  const [problem, setProblemAt] = useState<{ url: string; text: string } | null>(null);
  const [doubt, setDoubt] = useState<{ url: string; code: string; shifts: DayShift[]; reason: string; approve: boolean } | null>(null);
  const setProblem = (text: string | null) => setProblemAt(text ? { url, text } : null);

  const save = async (shifts: DayShift[], reason: string, approve: boolean, confirmed = false) => {
    const found = read.data?.day;
    if (saving.current || !found) return;
    const why = reason.trim();
    const same = JSON.stringify(toRequest(shifts)) === JSON.stringify(toRequest(found.shifts));
    // Changed after it was approved: the times may well be right, and only the approval is missing.
    const onlyApprove = same && approve && changedAfterApproval;
    const missing = shifts.some((s) => !s.start && !s.end) || (approve && !complete(shifts)) ? 'times'
      : onlyApprove ? null
      : same ? 'nothing'
      : why.length < 3 ? 'reason' : null;
    if (missing) { setProblem(t(`correct.error_${missing}`)); return; }

    // Only after the approval: read before it, the list would still ask for the hours just approved.
    const readHoursAgain = () => client.invalidateQueries({ queryKey: ['decisions-hours'] });
    saving.current = true;
    setBusy(true);
    setProblem(null);
    setDoubt(null);
    try {
      if (onlyApprove) {
        // The server approves the punches of this moment, so they have to be the ones on the screen.
        const now = await apiClient.get<TimesheetDay>(url).catch(() => null);
        if (now?.version !== found.version) {
          setProblem(t(now ? 'correct.error_changed' : 'correct.error_approve'));
          if (now) await read.refetch();
          return;
        }
      } else {
        try {
          const saved = await apiClient.put<TimesheetDay>(url, { version: found.version, reason: why, shifts: toRequest(shifts), ...(confirmed ? { confirmed } : {}) });
          // What the server kept is what the screen holds from now on.
          client.setQueryData(key, { day: saved, proposed: null });
        } catch (e: any) {
          if (DOUBTS.includes(e?.code)) { setDoubt({ url, code: e.code, shifts, reason: why, approve }); return; }
          setProblem(t(e?.statusCode === 0 ? 'errors.network' : REASONS.includes(e?.code) ? `correct.error_${e.code}` : 'correct.error_save'));
          if (e?.code === 'changed') await read.refetch();
          return;
        }
      }
      if (approve) {
        try {
          await apiClient.put(`/api/companies/${companyId}/shiftsummaryapprovals`, { personId, day: `${day}T00:00:00Z`, status: 'approved' });
        } catch (e: any) {
          setProblem(t(e?.code === APPROVE_REFUSED ? 'correct.error_own_hours' : 'correct.error_approve'));
          return;
        } finally {
          readHoursAgain();
        }
      } else readHoursAgain();
      toast.success(t(approve ? 'correct.saved_approved' : 'correct.saved', { name: found.personName }));
      router.navigate({ pathname: '/(tabs)/approvals', params: { kind: 'hours' } } as any);
    } finally {
      saving.current = false;
      setBusy(false);
    }
  };

  return {
    allowed, busy, save,
    canApprove: approves && read.data?.day.ownApproval !== 'another',
    // Why one's own day can't be approved here, or what the record will say when it is.
    own: approves ? read.data?.day.ownApproval ?? null : null,
    problem: problem?.url === url ? problem.text : null,
    doubt: doubt?.url === url ? doubt : null,
    dropDoubt: () => setDoubt(null),
    day: read.data?.day, proposed: read.data?.proposed, sites: sites.data ?? [],
    loading: read.isLoading, failed: read.isError, refetch: read.refetch,
  };
}
