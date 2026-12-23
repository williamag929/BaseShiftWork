import { useMemo, useRef, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useAccess } from '@/hooks/useAccess';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { apiClient } from '@/services/api-client';
import { scheduleService } from '@/services/schedule.service';
import { timeOffRequestService } from '@/services/time-off-request.service';
import { useAuthStore } from '@/store/authStore';
import type { DayHours } from '@/types/api';
import { apiError } from '@/utils/apiError';
import { formatDay, localDay } from '@/utils/date.utils';
import { addDays, requestDay } from '@/utils/hours';
import { labelOf } from '@/utils/labels';
import { hoursToApprove } from '@/utils/team';

export interface Decision {
  id: string;
  kind: 'time_off' | 'hours';
  title: string;
  facts: { text: string; bad?: boolean }[];
  yes: string;
  approve: () => Promise<void>;
  decline?: () => Promise<void>;
}

/** An error whose message is already written for the person. */
class Told extends Error {}

const DAYS_BACK = 7;
const num = (hours: number) => String(Math.round(hours * 100) / 100);

/** What is waiting for this person's decision, already read and summed up. */
export function useDecisions() {
  const { t } = useTranslation();
  const toast = useToast();
  const client = useQueryClient();
  const { companyId, personId } = useAuthStore();
  const { can } = useAccess();
  const [busy, setBusy] = useState(false);
  const acting = useRef(false);
  const seesTimeOff = can('timeoff-requests.approve') && can('timeoff-requests.read');
  const approvesHours = can('shift-summary-approvals.update');
  const correctsHours = can('shift-events.update') && can('schedule-shift-summaries.read');
  const seesHours = correctsHours || (approvesHours && can('schedule-shift-summaries.read'));

  const timeOff = useQuery({
    queryKey: ['decisions-time-off', companyId, personId],
    enabled: seesTimeOff,
    staleTime: 20_000,
    queryFn: async () => {
      const pending = (await timeOffRequestService.getAllPending(companyId)).filter((r) => r.personId !== personId);
      return Promise.all(pending.map(async (r) => {
        const [start, end] = [requestDay(r.startDate), requestDay(r.endDate)];
        const shifts = await scheduleService.getPersonShifts(companyId, r.personId, localDay(start), localDay(addDays(end, 2))).then((all) => all.filter((x) => String(x.startDate).slice(0, 10) <= localDay(end)).length, () => null);
        return { ...r, start, end, shifts };
      }));
    },
  });

  const readHours = async () => {
    const today = new Date();
    return hoursToApprove(await apiClient.get<DayHours[]>(`/api/companies/${companyId}/scheduleshiftsummaries`, {
      params: { startDate: localDay(addDays(today, -DAYS_BACK)), endDate: localDay(addDays(today, -1)) },
    }), personId);
  };
  const hours = useQuery({
    queryKey: ['decisions-hours', companyId, personId],
    enabled: seesHours,
    staleTime: 20_000,
    queryFn: readHours,
  });

  const list = useMemo<Decision[]>(() => {
    const act = (work: () => Promise<string>) => async () => {
      if (acting.current) return;
      acting.current = true;
      setBusy(true);
      try {
        toast.success(await work());
      } catch (e: any) {
        toast.error(e instanceof Told ? e.message : apiError(t, e, 'decide.failed'));
      } finally {
        await Promise.all([client.invalidateQueries({ queryKey: ['decisions-time-off'] }), client.invalidateQueries({ queryKey: ['decisions-hours'] })]);
        acting.current = false;
        setBusy(false);
      }
    };
    const requests = (timeOff.data ?? []).map((r): Decision => {
      const name = r.personName ?? '';
      const days = r.start.getTime() === r.end.getTime() ? formatDay(r.start) : t('decide.days', { from: formatDay(r.start), to: formatDay(r.end) });
      return {
        id: `time-off-${r.timeOffRequestId}`, kind: 'time_off',
        title: t('decide.time_off', { name, days }),
        facts: [
          { text: [labelOf(t, 'time_off_type', r.type), r.hoursRequested ? t('decide.hours', { hours: num(r.hoursRequested) }) : ''].filter(Boolean).join(', ') },
          ...(r.reason ? [{ text: t('decide.reason', { reason: r.reason }) }] : []),
          ...(r.shifts === null ? [] : [r.shifts ? { text: t(r.shifts === 1 ? 'decide.has_shift' : 'decide.has_shifts', { count: r.shifts }), bad: true } : { text: t('decide.no_shifts') }]),
        ],
        yes: t('decide.approve'),
        approve: act(async () => { await timeOffRequestService.decide(companyId, r.timeOffRequestId, true); return t('decide.approved', { name }); }),
        decline: act(async () => { await timeOffRequestService.decide(companyId, r.timeOffRequestId, false); return t('decide.declined', { name }); }),
      };
    });
    const byDay = new Map<string, DayHours[]>();
    for (const row of approvesHours ? hours.data?.ready ?? [] : []) byDay.set(row.day.slice(0, 10), [...(byDay.get(row.day.slice(0, 10)) ?? []), row]);
    const days = [...byDay.entries()].sort(([a], [b]) => a.localeCompare(b)).map(([day, rows]): Decision => ({
      id: `hours-${day}`, kind: 'hours',
      title: t(rows.length === 1 ? 'decide.day_hours_one' : 'decide.day_hours', { count: rows.length, day: formatDay(requestDay(`${day}T00:00:00Z`)) }),
      facts: [
        { text: t('decide.complete') },
        { text: t('decide.total', { hours: num(rows.reduce((sum, r) => sum + r.totalHours, 0)) }) },
        { text: rows.map((r) => `${r.personName} ${num(r.totalHours)}`).join(', ') },
        ...(rows.some((r) => r.ownApproval === 'self') ? [{ text: t('decide.own_self') }] : []),
      ],
      yes: t(rows.length === 1 ? 'decide.approve_one' : 'decide.approve_all', { count: rows.length }),
      approve: act(async () => {
        // The server approves the punches of this moment, so they have to be the ones on the screen.
        const now = (await readHours()).ready.filter((r) => r.day.slice(0, 10) === day);
        const same = rows.every((r) => now.some((n) => n.personId === r.personId && n.totalHours === r.totalHours));
        if (!same) throw new Told(t('decide.changed'));
        const answers = await Promise.allSettled(rows.map((r) =>
          apiClient.put(`/api/companies/${companyId}/shiftsummaryapprovals`, { personId: r.personId, day: `${day}T00:00:00Z`, status: 'approved' })));
        const failed = answers.filter((a) => a.status === 'rejected').length;
        if (failed) throw new Told(t('decide.some_failed', { done: rows.length - failed, failed }));
        return t('decide.hours_approved', { count: rows.length });
      }),
    }));
    return [...requests, ...days];
  }, [timeOff.data, hours.data, approvesHours, companyId, t, client]); // eslint-disable-line react-hooks/exhaustive-deps

  return {
    list, busy,
    state: { time_off: timeOff, hours },
    toReview: hours.data?.toReview ?? 0,
    odd: correctsHours ? hours.data?.odd ?? [] : [],
    working: hours.data?.working ?? [],
    ownWaiting: approvesHours ? hours.data?.mine.length ?? 0 : 0,
    correctsHours,
    loading: (seesTimeOff && timeOff.isLoading) || (seesHours && hours.isLoading),
    failed: timeOff.isError || hours.isError,
  };
}
