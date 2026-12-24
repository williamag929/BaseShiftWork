import { useEffect, useMemo, useState } from 'react';
import { ActivityIndicator } from 'react-native';
import { keepPreviousData, useQueries, useQuery } from '@tanstack/react-query';
import { useLocalSearchParams, useRouter } from 'expo-router';
import { mySitesQuery, plansAt } from '@/hooks/useAccess';
import { Draft, Fact, H2, Page, Panel, Quiet, Row, Rows, Title } from '@/components/kit';
import { candidateText, Choice, Choices, Conflicts, hoursText, PersonSearch, refusalText } from '@/components/planning';
import { Button } from '@/components/ui';
import { usePeopleNames } from '@/hooks/useContent';
import { useOnce, usePlanningRules, useShiftHistory, useShiftsChanged, useSites, useVisit, useWorkers } from '@/hooks/usePlanning';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { planningService, type Candidate, type Conflict } from '@/services/planning.service';
import { useAuthStore } from '@/store/authStore';
import { useModeStore } from '@/store/modeStore';
import { colors } from '@/styles/tokens';
import { formatDay, formatWeekday, localDay } from '@/utils/date.utils';
import { requestDay, startOfWeek } from '@/utils/hours';
import { copyWeek, draftOf, endsAt, shiftDay, startsAt, type PlanShift } from '@/utils/shiftPlan';

const BACK = '/(tabs)/team';
/** Held lines somebody is proposed for without being asked. Each search is a heavy call in a large company. */
const MOST_SUGGESTED = 3;
/** With one of these a shift starts left out; the person may still take it, unless the server would refuse it. */
const held = (conflicts: Conflict[]) => conflicts.some((c) => c.blocking || c.code === 'away' || c.code === 'inactive');

const hoursBetween = (p: PlanShift) => (Date.parse(endsAt(p)) - Date.parse(startsAt(p))) / 3_600_000;

/** The same line of the proposal however the list changes around it. */
const keyOf = (p: PlanShift) => `${p.day}|${p.locationId}|${p.personId}|${p.start}`;

export default function PlanWeekScreen() {
  const params = useLocalSearchParams<{ week?: string }>();
  const rules = usePlanningRules();
  const visit = useVisit();
  const week = params.week ?? localDay(startOfWeek(new Date(), rules.data?.firstDayOfWeek));
  return <Proposal key={`${week}|${visit}`} week={week} />;
}

function Proposal({ week }: { week: string }) {
  const { t } = useTranslation();
  const router = useRouter();
  const toast = useToast();
  const changed = useShiftsChanged();
  const { companyId, personId } = useAuthStore();
  // Nothing is proposed until it is known which sites are theirs to plan.
  const mine = useQuery({ ...mySitesQuery(companyId, personId), enabled: !!companyId, staleTime: 60_000 });
  const { data: names } = usePeopleNames();
  const { data: sites } = useSites();
  const { data: workers } = useWorkers();
  const history = useShiftHistory(week);
  const [made, setMade] = useState<string[]>([]);
  const proposed = useMemo(() => {
    const within = (from: string) => (p: PlanShift) => p.day >= from && p.day < shiftDay(from, 7);
    if (mine.isPending) return [];
    return copyWeek((history.data ?? []).filter(within(shiftDay(week, -7))).filter(plansAt(mine.data)), (history.data ?? []).filter(within(week)))
      .filter((p) => !made.includes(keyOf(p)));
  }, [history.data, week, made, mine.data, mine.isPending]);
  const [replaced, setReplaced] = useState<Record<string, number>>({});
  const [chosen, setChosen] = useState<Record<string, boolean>>({});
  const [looking, setLooking] = useState<string | null>(null);
  const [failures, setFailures] = useState<{ shift: PlanShift; why: string }[]>([]);
  const [busy, once] = useOnce();
  /** Who was tried on a line and did not fit beside the rest of the proposal, with what was in the way. */
  const [unfit, setUnfit] = useState<Record<string, Record<number, Conflict[]>>>({});
  const shifts = proposed.map((p) => (replaced[keyOf(p)] ? { ...p, personId: replaced[keyOf(p)] } : p));
  const sought = proposed.find((p) => keyOf(p) === looking);

  const check = useQuery({
    queryKey: ['shift-checks', companyId, shifts.map(draftOf)],
    enabled: !!companyId && shifts.length > 0,
    placeholderData: keepPreviousData,
    gcTime: 0,
    queryFn: () => planningService.check(companyId, shifts),
  });
  const candidates = useQuery({
    queryKey: ['shift-candidates', companyId, sought ? draftOf(sought) : null],
    enabled: !!companyId && !!sought,
    gcTime: 0,
    queryFn: () => planningService.candidates(companyId, sought!),
  });

  // The kept answer may be of a list with one line more or less: it is matched by what was asked, not by place.
  const conflicts = (i: number) => {
    const asked = draftOf(shifts[i]);
    return check.data?.shifts.find((c) => c.personId === asked.personId && c.start.slice(0, 16) === asked.start.slice(0, 16))?.conflicts ?? [];
  };
  const included = (i: number) => !conflicts(i).some((c) => c.blocking) && (chosen[keyOf(proposed[i])] ?? !held(conflicts(i)));
  const picked = shifts.filter((_, i) => included(i));
  const assisted = useModeStore((m) => m.mode) === 'assistant';
  const troubled = assisted ? shifts.map((p, i) => ({ p, key: keyOf(proposed[i]), i })).filter((x) => !replaced[x.key] && held(conflicts(x.i))).slice(0, MOST_SUGGESTED) : [];
  const offers = useQueries({
    queries: troubled.map(({ p }) => ({
      queryKey: ['shift-candidates', companyId, draftOf(p)], gcTime: 0, queryFn: () => planningService.candidates(companyId, p),
    })),
  });
  // The server does not know the rest of this proposal: who already has a line that day is not proposed for another.
  const busyOn = new Set(shifts.map((p) => `${p.personId}|${p.day}`));
  const suggested: Record<string, Candidate> = {};
  troubled.forEach(({ p, key }, n) => {
    const free = offers[n]?.data?.find((c) => !c.conflicts.length && !unfit[key]?.[c.personId] && !busyOn.has(`${c.personId}|${p.day}`));
    if (!free) return;
    suggested[key] = free;
    busyOn.add(`${free.personId}|${p.day}`);
  });
  // The proposal as it would be with the suggestions taken: the server counts its lines against each other.
  const trial = shifts.map((p, i) => {
    const key = keyOf(proposed[i]);
    return { p: suggested[key] ? { ...p, personId: suggested[key].personId } : p, key, i };
  }).filter((x) => !!suggested[x.key] || included(x.i));
  const trialCheck = useQuery({
    queryKey: ['shift-checks', companyId, 'trial', trial.map((x) => draftOf(x.p))],
    enabled: !!companyId && Object.keys(suggested).length > 0,
    gcTime: 0,
    queryFn: () => planningService.check(companyId, trial.map((x) => x.p)),
  });
  // Per person, one suggestion goes at a time, the last one: the earlier ones may fit without it.
  const misfits: Record<number, { key: string; found: Conflict[] }> = {};
  if (trialCheck.data) {
    const inWay: Record<number, Conflict[]> = {};
    trial.forEach((x, n) => {
      // What a line already had without the suggestions is not their doing.
      const had = suggested[x.key] ? [] : conflicts(x.i).map((c) => c.code);
      const added = (trialCheck.data!.shifts[n]?.conflicts ?? []).filter((c) => !had.includes(c.code));
      if (added.length) inWay[x.p.personId] = [...(inWay[x.p.personId] ?? []), ...added];
    });
    trial.forEach((x) => {
      const id = suggested[x.key]?.personId;
      if (id && inWay[id]) misfits[id] = { key: x.key, found: inWay[id] };
    });
  }
  const anyMisfit = Object.keys(misfits).length > 0;
  const toDrop = JSON.stringify(misfits);
  useEffect(() => {
    const drop = Object.entries(JSON.parse(toDrop) as typeof misfits);
    if (!drop.length) return;
    setUnfit((u) => drop.reduce((all, [id, m]) => ({ ...all, [m.key]: { ...all[m.key], [Number(id)]: m.found } }), u));
  }, [toDrop]);
  /** Shown only once the whole proposal was checked with it. */
  const shown = (key: string) => (trialCheck.data && !anyMisfit ? suggested[key] : undefined);
  const noneFree = (key: string) => {
    const n = troubled.findIndex((x) => x.key === key);
    return n >= 0 && !!offers[n]?.data && !suggested[key];
  };
  /** The candidate with what this proposal already gives them, on lines other than this one. */
  const withProposal = (c: Candidate, key: string): Candidate => {
    const at = trial.findIndex((x) => x.key === key);
    // Their own lines count wherever they are; suggestions, the ones before this one.
    const before = trial.filter((x, n) => x.key !== key && x.p.personId === c.personId && (!suggested[x.key] || at < 0 || n < at));
    const offered = suggested[key]?.personId === c.personId;
    return {
      ...c,
      weekHours: c.weekHours + before.reduce((sum, x) => sum + hoursBetween(x.p), 0),
      conflicts: unfit[key]?.[c.personId] ?? ((offered && trialCheck.data?.shifts[at]?.conflicts) || c.conflicts),
    };
  };
  const name = (id: number) => names?.[id] ?? t('team.unknown');
  const one = (key: string, count: number) => t(count === 1 ? `${key}_one` : key, { count });
  const dayText = (day: string) => `${formatWeekday(requestDay(day))} ${requestDay(day).getDate()}`;

  const create = (tell: boolean) => once(async () => {
    const created: string[] = [];
    const failed: { shift: PlanShift; why: string }[] = [];
    // One at a time: the server checks each against the ones before.
    for (let i = 0; i < shifts.length; i++) {
      if (!included(i)) continue;
      try {
        await planningService.create(companyId, shifts[i], { acceptWarnings: true, tell });
        created.push(keyOf(proposed[i]));
      } catch (error) {
        failed.push({ shift: shifts[i], why: refusalText(t, error) });
      }
    }
    setMade((m) => [...m, ...created]);
    setReplaced({});
    setChosen({});
    setUnfit({});
    setLooking(null);
    setFailures(failed);
    await changed();
    if (created.length) toast.success(one('plan.created', created.length));
    if (!failed.length) router.navigate(BACK as any);
  });

  const publishes = !!check.data?.publishesOnSave;
  const where = [...new Set(picked.map((p) => sites?.find((x) => x.locationId === p.locationId)?.name).filter(Boolean))].join(', ');
  const off = !picked.length || check.isFetching;
  const foot = !check.data || !shifts.length ? undefined : publishes && check.data.tellsNew ? (
    <>
      <Quiet>{one('plan.create_publishes', picked.length)}</Quiet>
      <Button label={t(picked.length === 1 ? 'plan.publish_tell_at_one' : 'plan.publish_tell_at', { count: picked.length, sites: where })} onPress={() => create(true)} loading={busy} disabled={off} />
      <Button variant="secondary" label={t('plan.publish_quiet')} onPress={() => create(false)} disabled={busy || off} />
    </>
  ) : (
    <Button
      label={publishes ? t(picked.length === 1 ? 'plan.publish_at_one' : 'plan.publish_at', { count: picked.length, sites: where }) : one('plan.create', picked.length)}
      onPress={() => create(true)} loading={busy} disabled={off}
    />
  );

  return (
    <Page back={BACK} foot={foot}>
      <Title title={t('plan.proposal')} text={t('decide.days', { from: formatDay(requestDay(week)), to: formatDay(requestDay(shiftDay(week, 6))) })} />
      {failures.length > 0 && (
        <Panel>
          <H2>{t('plan.not_created_title')}</H2>
          {failures.map(({ shift, why }) => <Fact key={keyOf(shift)} bad>{`${name(shift.personId)} · ${dayText(shift.day)}: ${why}`}</Fact>)}
        </Panel>
      )}
      {history.isError || check.isError ? <Quiet>{t('schedule.error')}</Quiet>
        : !history.data || mine.isPending || (shifts.length > 0 && !check.data) ? <ActivityIndicator color={colors.primary} />
        : !shifts.length ? <Quiet>{t('plan.proposal_empty')}</Quiet> : (
          <>
            <Draft><Fact note>{t(publishes ? 'plan.proposal_text_publishes' : 'plan.proposal_text')}</Fact></Draft>
            {shifts.map((p, i) => {
              const key = keyOf(proposed[i]);
              const found = conflicts(i);
              const take = (personId: number) => {
                setReplaced((r) => ({ ...r, [key]: personId }));
                setChosen(({ [key]: _, ...rest }) => rest);
                setLooking(null);
              };
              return (
                <Panel key={key}>
                  <H2>{`${dayText(p.day)} · ${name(p.personId)}`}</H2>
                  <Quiet>{[sites?.find((x) => x.locationId === p.locationId)?.name, hoursText(p.start, p.end)].filter(Boolean).join(', ')}</Quiet>
                  <Conflicts conflicts={found} />
                  {shown(key) && (
                    <>
                      <Fact note>{t('propose.suggest', { name: shown(key)!.name, why: candidateText(t, withProposal(shown(key)!, key)) })}</Fact>
                      <Choices><Choice label={t('propose.put', { name: shown(key)!.name })} on={false} onPress={() => take(shown(key)!.personId)} /></Choices>
                    </>
                  )}
                  {noneFree(key) && <Quiet>{t('propose.nobody')}</Quiet>}
                  <Choices>
                    {!found.some((c) => c.blocking) && (
                      <Choice label={t(included(i) ? 'plan.include' : 'plan.left_out')} on={included(i)} onPress={() => setChosen((c) => ({ ...c, [key]: !included(i) }))} />
                    )}
                    {found.length > 0 && <Choice label={t('plan.find')} on={looking === key} onPress={() => setLooking(looking === key ? null : key)} />}
                  </Choices>
                  {looking === key && (
                    <>
                      {candidates.data?.length ? (
                        <Rows>
                          {candidates.data.map((c) => <Row key={c.personId} title={c.name} text={candidateText(t, withProposal(c, key))} onPress={() => take(c.personId)} />)}
                        </Rows>
                      ) : candidates.data ? <Quiet>{t('plan.nobody')}</Quiet> : <ActivityIndicator color={colors.primary} />}
                      <PersonSearch people={workers ?? []} onPick={take} />
                    </>
                  )}
                </Panel>
              );
            })}
          </>
        )}
    </Page>
  );
}
