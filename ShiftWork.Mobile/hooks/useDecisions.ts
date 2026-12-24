import { useMemo, useRef, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useAccess } from '@/hooks/useAccess';
import { usePeopleNames } from '@/hooks/useContent';
import { useSites } from '@/hooks/usePlanning';
import { useProposals } from '@/hooks/useProposals';
import { useToast } from '@/hooks/useToast';
import { useWaiting } from '@/hooks/useWaiting';
import { useTranslation } from '@/i18n';
import { apiClient } from '@/services/api-client';
import { planningService } from '@/services/planning.service';
import { shiftOfferService, type WaitingOffer } from '@/services/shift-offer.service';
import { scheduleService } from '@/services/schedule.service';
import { timeOffRequestService } from '@/services/time-off-request.service';
import { useAuthStore } from '@/store/authStore';
import type { DayHours } from '@/types/api';
import { apiError } from '@/utils/apiError';
import { formatDay, localDay } from '@/utils/date.utils';
import { addDays, requestDay } from '@/utils/hours';
import { labelOf } from '@/utils/labels';
import { hoursToApprove } from '@/utils/team';
import { candidateText, answerText, conflictText, hoursText, refusalText } from '@/components/planning';
import { useRouter } from 'expo-router';

export interface Decision {
  id: string;
  kind: 'yes' | 'time_off' | 'hours' | 'cover' | 'week';
  title: string;
  facts: { text: string; bad?: boolean; note?: boolean }[];
  yes: string;
  approve: () => Promise<void>;
  decline?: () => Promise<void>;
  /** Further ways out, each one the person's own tap. */
  others?: { label: string; onPress: () => unknown }[];
  /** Still being prepared: no button yet, so none changes under the finger. */
  pending?: boolean;
}

/** An error whose message is already written for the person. */
class Told extends Error {}

const DAYS_BACK = 7;
const num = (hours: number) => String(Math.round(hours * 100) / 100);

/** What is waiting for this person's decision, already read and summed up. */
export function useDecisions(later?: string[]) {
  const { t } = useTranslation();
  const toast = useToast();
  const client = useQueryClient();
  const { companyId, personId } = useAuthStore();
  const { can } = useAccess();
  const [busy, setBusy] = useState(false);
  const acting = useRef(false);
  const router = useRouter();
  const waiting = useWaiting();
  // A shift somebody said yes to has its card already: nobody else is looked for.
  const answered = waiting.data?.map((w) => `cover-${w.shiftId}`) ?? [];
  const proposals = useProposals(later && [...later, ...answered]);
  const { data: names } = usePeopleNames();
  const { data: sites } = useSites();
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
        // An approved day off can leave a shift without anybody, so the proposals are read again too.
        await Promise.all(['decisions-time-off', 'decisions-approved', 'decisions-hours', 'plan-history', 'shift-offers-waiting', 'shift-offer-answers'].map((key) => client.invalidateQueries({ queryKey: [key] })));
        acting.current = false;
        setBusy(false);
      }
    };
    const yeses = (waiting.data ?? []).map((w): Decision => {
      const day = formatDay(requestDay(`${w.start.slice(0, 10)}T00:00:00Z`));
      const open = () => router.push({ pathname: '/(tabs)/shift-edit', params: { id: w.shiftId } } as any);
      const blocked = w.why.some((c) => c.blocking);
      return {
        id: `yes-${w.requestId}-${w.personId}`, kind: 'yes',
        title: t('yeses.title', { name: w.name, day }),
        facts: [
          { text: [w.locationName, hoursText(w.start.slice(11, 16), w.end.slice(11, 16))].filter(Boolean).join(', ') },
          { text: w.holderName ? t('yeses.holder', { name: w.holderName }) : t('yeses.nobody') },
          ...w.why.map((c) => ({ text: conflictText(t, c), bad: true })),
          ...(w.isRest ? [{ text: t('offers.rest_given'), note: true }] : []),
        ],
        yes: t(blocked ? 'yeses.see' : 'yeses.confirm'),
        approve: blocked ? async () => { open(); } : act(async () => {
          const told = (x: WaitingOffer) => JSON.stringify([x.version, x.why]);
          try {
            // What is confirmed has to be what was on the card, and a new warning was not on it.
            const now = (await shiftOfferService.waiting(companyId)).find((x) => x.requestId === w.requestId && x.personId === w.personId);
            if (!now || told(now) !== told(w)) throw new Told(t('propose.changed'));
            await shiftOfferService.confirm(companyId, w.requestId, w.personId, w.version);
          } catch (error) {
            throw error instanceof Told ? error : new Told(refusalText(t, error));
          }
          return t('offers.given', { name: w.name });
        }),
        others: blocked ? [] : [{ label: t('yeses.see'), onPress: open }],
      };
    });
    const requests = (timeOff.data ?? []).map((r): Decision => {
      const name = r.personName ?? '';
      const days = r.start.getTime() === r.end.getTime() ? formatDay(r.start) : t('decide.days', { from: formatDay(r.start), to: formatDay(r.end) });
      return {
        id: `time-off-${r.timeOffRequestId}`, kind: 'time_off',
        title: t('decide.time_off', { name, days }),
        facts: [
          { text: [labelOf(t, 'time_off_type', r.type), r.hoursRequested ? t('decide.hours', { hours: num(r.hoursRequested) }) : ''].filter(Boolean).join(', ') },
          ...(r.ptoBalanceNow == null || r.hoursRequested == null ? [] : [{ text: t('decide.balance', { left: num(r.ptoBalanceNow), after: num(r.ptoBalanceNow - r.hoursRequested) }), bad: r.ptoBalanceNow < r.hoursRequested }]),
          ...(r.reason ? [{ text: t('decide.reason', { reason: r.reason }) }] : []),
          ...(r.shifts === null ? [] : [r.shifts ? { text: t(r.shifts === 1 ? 'decide.has_shift' : 'decide.has_shifts', { count: r.shifts }), bad: true } : { text: t('decide.no_shifts') }]),
        ],
        yes: t('decide.approve'),
        approve: act(async () => {
          await timeOffRequestService.decide(companyId, r.timeOffRequestId, true);
          client.removeQueries({ queryKey: ['cover-check'] });
          return t('decide.approved', { name });
        }),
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
    const name = (id: number) => names?.[id] ?? t('team.unknown');
    const covers = proposals.covers.filter((c) => !answered.includes(`cover-${c.shift.scheduleId}`)).map(({ shift, conflicts, candidate, tellsNew, tellsChanges, pending, unread, answers = [] }): Decision => {
      const day = formatDay(requestDay(`${shift.day}T00:00:00Z`));
      const site = sites?.find((x) => x.locationId === shift.locationId)?.name;
      const open = () => router.push({ pathname: '/(tabs)/shift-edit', params: { id: shift.scheduleId } } as any);
      const card = {
        id: `cover-${shift.scheduleId}`, kind: 'cover' as const,
        title: t('propose.cover', { name: name(shift.personId), day }),
        facts: [
          { text: [site, hoursText(shift.start, shift.end)].filter(Boolean).join(', ') },
          ...conflicts.map((c) => ({ text: conflictText(t, c), bad: true })),
          // A tick is for what is settled in favour; an open or a refused answer is only information.
          ...answers.map((a) => ({ text: `${a.name}: ${answerText(t, a)}`, note: a.answer !== 'accepted' })),
        ],
      };
      // Asking several is another way to the same end; the proposal stays one tap.
      const several = can('replacement-requests.create') && can('replacement-requests.update') ? [{
        label: t(answers.length ? 'offers.see' : 'offers.offer_several'),
        onPress: async () => router.push({ pathname: '/(tabs)/shift-edit', params: { id: shift.scheduleId, ...(answers.length ? {} : { offer: '1' }) } } as any),
      }] : [];
      if (pending) return { ...card, pending: true, yes: t('propose.choose'), approve: async () => { open(); } };
      if (!candidate) return { ...card, facts: [...card.facts, { text: t(unread ? 'propose.unread' : 'propose.nobody') }], yes: t('propose.choose'), approve: async () => { open(); }, others: several };
      const told = [...(tellsChanges ? [name(shift.personId)] : []), ...(tellsNew ? [candidate.name] : [])];
      const give = (tell: boolean) => act(async () => {
        try {
          // What made the person free may have changed since the card was prepared.
          const found = (await planningService.check(companyId, [{ ...shift, personId: candidate.personId }])).shifts[0]?.conflicts ?? [];
          if (found.length) {
            client.removeQueries({ queryKey: ['cover-check'] });
            client.removeQueries({ queryKey: ['cover-candidates'] });
            throw new Told(t('propose.cannot', { name: candidate.name, why: found.map((c) => conflictText(t, c)).join(' · ') }));
          }
          // Without accepting warnings: the person proposed had none, so one that appeared since is a reason to stop.
          const outcome = await planningService.update(companyId, shift.scheduleId!, { personId: candidate.personId, reviewed: shift }, { acceptWarnings: false, tell });
          if (outcome !== 'done') throw new Told(t('propose.changed'));
        } catch (error) {
          throw error instanceof Told ? error : new Told(refusalText(t, error));
        }
        return t('propose.given', { name: candidate.name });
      });
      return {
        ...card,
        facts: [
          ...card.facts,
          { text: t('propose.suggest', { name: candidate.name, why: candidateText(t, candidate) }) },
          { text: told.length ? t('plan.who_told', { names: told.join(', ') }) : t('plan.no_notices') },
        ],
        yes: t(told.length ? 'propose.give_tell' : 'propose.give', { name: candidate.name }),
        approve: give(true),
        others: [
          ...(told.length ? [{ label: t('propose.give_quiet'), onPress: give(false) }] : []),
          { label: t('propose.other'), onPress: open },
          ...several,
        ],
      };
    });
    const week = proposals.nextWeek;
    const next: Decision[] = !week ? [] : [{
      id: `week-${week.week}`, kind: 'week',
      title: t(week.count === 1 ? 'propose.week_one' : 'propose.week', { count: week.count }),
      facts: [
        { text: t('propose.week_from') },
        ...(week.troubled.length ? [{ text: t('propose.week_trouble', { names: week.troubled.map(name).join(', ') }), bad: true }] : []),
        { text: t('propose.week_nothing') },
      ],
      yes: t('propose.week_open'),
      approve: async () => { router.navigate({ pathname: '/(tabs)/plan-week', params: { week: week.week } } as any); },
      others: [{ label: t('propose.week_closed'), onPress: () => proposals.closeWeek(week.week) }],
    }];
    return [...yeses, ...requests, ...days, ...covers, ...next];
  }, [waiting.data, timeOff.data, hours.data, proposals.covers, proposals.nextWeek, names, sites, approvesHours, companyId, t, client]); // eslint-disable-line react-hooks/exhaustive-deps

  return {
    list, busy,
    state: { time_off: timeOff, hours },
    waiting,
    toReview: hours.data?.toReview ?? 0,
    odd: correctsHours ? hours.data?.odd ?? [] : [],
    working: hours.data?.working ?? [],
    both: hours.data?.both ?? [],
    ownWaiting: approvesHours ? hours.data?.mine.length ?? 0 : 0,
    correctsHours,
    loading: (seesTimeOff && timeOff.isLoading) || (seesHours && hours.isLoading) || waiting.isLoading || proposals.loading,
    failed: timeOff.isError || hours.isError || waiting.isError || proposals.failed,
  };
}
