import { useMemo, useState } from 'react';
import { ActivityIndicator } from 'react-native';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useLocalSearchParams, useRouter } from 'expo-router';
import { Draft, Fact, H2, Page, Panel, Quiet, Row, Rows, Title } from '@/components/kit';
import { Choice, Choices, Conflicts, hoursText } from '@/components/planning';
import { Button } from '@/components/ui';
import { usePeopleNames } from '@/hooks/useContent';
import { useShiftHistory, useShiftsChanged, useSites } from '@/hooks/usePlanning';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { planningService, type Conflict } from '@/services/planning.service';
import { useAuthStore } from '@/store/authStore';
import { colors } from '@/styles/tokens';
import { formatDay, formatWeekday, localDay } from '@/utils/date.utils';
import { requestDay, startOfWeek } from '@/utils/hours';
import { copyWeek, draftOf, shiftDay, type PlanShift } from '@/utils/shiftPlan';

const BACK = '/(tabs)/team';
/** With one of these a shift starts left out; the person may still take it, unless the server would refuse it. */
const held = (conflicts: Conflict[]) => conflicts.some((c) => c.blocking || c.code === 'away' || c.code === 'inactive');

export default function PlanWeekScreen() {
  const params = useLocalSearchParams<{ week?: string }>();
  const week = params.week ?? localDay(startOfWeek(new Date()));
  return <Proposal key={week} week={week} />;
}

function Proposal({ week }: { week: string }) {
  const { t } = useTranslation();
  const router = useRouter();
  const toast = useToast();
  const changed = useShiftsChanged();
  const { companyId } = useAuthStore();
  const { data: names } = usePeopleNames();
  const { data: sites } = useSites();
  const history = useShiftHistory(week);
  const proposed = useMemo(() => {
    const within = (from: string) => (p: PlanShift) => p.day >= from && p.day < shiftDay(from, 7);
    return copyWeek((history.data ?? []).filter(within(shiftDay(week, -7))), (history.data ?? []).filter(within(week)));
  }, [history.data, week]);
  const [replaced, setReplaced] = useState<Record<number, number>>({});
  const [chosen, setChosen] = useState<Record<number, boolean>>({});
  const [looking, setLooking] = useState<number | null>(null);
  const [busy, setBusy] = useState(false);
  const shifts = proposed.map((p, i) => (replaced[i] ? { ...p, personId: replaced[i] } : p));

  const check = useQuery({
    queryKey: ['shift-checks', companyId, shifts.map(draftOf)],
    enabled: !!companyId && shifts.length > 0,
    placeholderData: keepPreviousData,
    queryFn: () => planningService.check(companyId, shifts),
  });
  const candidates = useQuery({
    queryKey: ['shift-candidates', companyId, looking === null ? null : draftOf(proposed[looking])],
    enabled: !!companyId && looking !== null,
    queryFn: () => planningService.candidates(companyId, proposed[looking!]),
  });

  const conflicts = (i: number) => check.data?.shifts[i]?.conflicts ?? [];
  const included = (i: number) => !conflicts(i).some((c) => c.blocking) && (chosen[i] ?? !held(conflicts(i)));
  const picked = shifts.filter((_, i) => included(i));
  const name = (id: number) => names?.[id] ?? t('team.unknown');
  const one = (key: string, count: number) => t(count === 1 ? `${key}_one` : key, { count });

  const create = async (tell: boolean) => {
    setBusy(true);
    let failed = 0;
    // One at a time: the server checks each against the ones before.
    for (const shift of picked) {
      try { await planningService.create(companyId, shift, { acceptWarnings: true, tell }); } catch { failed++; }
    }
    await changed();
    setBusy(false);
    if (failed) toast.error(one('plan.not_created', failed));
    else toast.success(one('plan.created', picked.length));
    router.navigate(BACK as any);
  };

  const publishes = !!check.data?.publishesOnSave;
  const foot = !check.data || !shifts.length ? undefined : publishes && check.data.tellsPeople ? (
    <>
      <Quiet>{t('plan.create_publishes', { count: picked.length })}</Quiet>
      <Button label={t('plan.save_tell')} onPress={() => create(true)} loading={busy} disabled={!picked.length || check.isFetching} />
      <Button variant="secondary" label={t('plan.save_quiet')} onPress={() => create(false)} disabled={busy || !picked.length || check.isFetching} />
    </>
  ) : <Button label={one('plan.create', picked.length)} onPress={() => create(true)} loading={busy} disabled={!picked.length || check.isFetching} />;

  return (
    <Page back={BACK} foot={foot}>
      <Title title={t('plan.proposal')} text={t('decide.days', { from: formatDay(requestDay(week)), to: formatDay(requestDay(shiftDay(week, 6))) })} />
      {history.isError || check.isError ? <Quiet>{t('schedule.error')}</Quiet>
        : !history.data || (shifts.length > 0 && !check.data) ? <ActivityIndicator color={colors.primary} />
        : !shifts.length ? <Quiet>{t('plan.proposal_empty')}</Quiet> : (
          <>
            <Draft><Fact note>{t('plan.proposal_text')}</Fact></Draft>
            {shifts.map((p, i) => {
              const date = requestDay(p.day);
              const found = conflicts(i);
              return (
                <Panel key={`${p.day}|${p.locationId}|${proposed[i].personId}|${p.start}`}>
                  <H2>{`${formatWeekday(date)} ${date.getDate()} · ${name(p.personId)}`}</H2>
                  <Quiet>{[sites?.find((x) => x.locationId === p.locationId)?.name, hoursText(p.start, p.end)].filter(Boolean).join(', ')}</Quiet>
                  <Conflicts conflicts={found} />
                  <Choices>
                    {!found.some((c) => c.blocking) && (
                      <Choice label={t(included(i) ? 'plan.include' : 'plan.left_out')} on={included(i)} onPress={() => setChosen((c) => ({ ...c, [i]: !included(i) }))} />
                    )}
                    {found.length > 0 && <Choice label={t('plan.find')} on={looking === i} onPress={() => setLooking(looking === i ? null : i)} />}
                  </Choices>
                  {looking === i && (
                    candidates.data?.length ? (
                      <Rows>
                        {candidates.data.map((c) => (
                          <Row
                            key={c.personId} title={c.name} text={t('plan.week_hours', { hours: c.weekHours })}
                            onPress={() => { setReplaced((r) => ({ ...r, [i]: c.personId })); setChosen(({ [i]: _, ...rest }) => rest); setLooking(null); }}
                          />
                        ))}
                      </Rows>
                    ) : candidates.data ? <Quiet>{t('plan.nobody')}</Quiet> : <ActivityIndicator color={colors.primary} />
                  )}
                </Panel>
              );
            })}
          </>
        )}
    </Page>
  );
}
