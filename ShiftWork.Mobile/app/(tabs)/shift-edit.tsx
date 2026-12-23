import { useMemo, useState } from 'react';
import { ActivityIndicator, StyleSheet, View } from 'react-native';
import { useQuery } from '@tanstack/react-query';
import { useLocalSearchParams, useRouter } from 'expo-router';
import { Chip, Draft, Fact, H2, Page, Panel, Quiet, Row, Rows, Title } from '@/components/kit';
import { Choice, Choices, clockText, Conflicts, hoursText, TimeButton } from '@/components/planning';
import { Button } from '@/components/ui';
import { useAccess } from '@/hooks/useAccess';
import { usePeopleNames } from '@/hooks/useContent';
import { useSeatRules, useShiftHistory, useShiftsChanged, useSites, useWorkers } from '@/hooks/usePlanning';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { planningService, type SaveOptions } from '@/services/planning.service';
import { scheduleService } from '@/services/schedule.service';
import { useAuthStore } from '@/store/authStore';
import { useModeStore } from '@/store/modeStore';
import { colors } from '@/styles/tokens';
import { apiError } from '@/utils/apiError';
import { formatWeekday, localDay } from '@/utils/date.utils';
import { requestDay, startOfWeek } from '@/utils/hours';
import { draftOf, shiftDay, toPlan, usualHours, type PlanShift } from '@/utils/shiftPlan';

const BACK = '/(tabs)/team';

export default function ShiftEditScreen() {
  const { t } = useTranslation();
  const { companyId } = useAuthStore();
  const params = useLocalSearchParams<{ id?: string; day?: string; site?: string }>();
  const id = params.id ? Number(params.id) : null;
  const saved = useQuery({
    queryKey: ['plan-history', companyId, 'one', id],
    enabled: !!companyId && id !== null,
    queryFn: async () => toPlan(await scheduleService.getScheduleById(companyId, id!)),
  });
  const day = saved.data?.day ?? params.day ?? localDay();
  const history = useShiftHistory(day);
  const sites = useSites();

  if ((id !== null && !saved.data) || !history.data || !sites.data) {
    const failed = saved.isError || history.isError || sites.isError;
    return (
      <Page back={BACK}>
        {failed ? <Quiet>{t('schedule.error')}</Quiet> : <ActivityIndicator color={colors.primary} />}
      </Page>
    );
  }

  const used = history.data.map((p) => p.locationId);
  const locationId = Number(params.site) || used.sort((a, b) => used.filter((x) => x === b).length - used.filter((x) => x === a).length)[0] || sites.data[0]?.locationId || 0;
  const start: PlanShift = saved.data ?? { personId: 0, locationId, areaId: 0, day, ...usualHours(history.data, locationId) };
  // Another shift starts with its own choices.
  return <Form key={`${id}|${params.day}|${params.site}`} original={saved.data ?? null} initial={start} history={history.data} />;
}

function Form({ original, initial, history }: { original: PlanShift | null; initial: PlanShift; history: PlanShift[] }) {
  const { t } = useTranslation();
  const router = useRouter();
  const toast = useToast();
  const { companyId } = useAuthStore();
  const { can } = useAccess();
  const mode = useModeStore((m) => m.mode);
  const changed = useShiftsChanged();
  const { data: names } = usePeopleNames();
  const { data: sites } = useSites();
  const { data: workers } = useWorkers();
  const seats = useSeatRules();
  const [form, setForm] = useState(initial);
  const [typedHours, setTypedHours] = useState(false);
  const [looking, setLooking] = useState(false);
  const [confirm, setConfirm] = useState<'save' | 'remove' | null>(null);
  const [busy, setBusy] = useState(false);
  const set = (change: Partial<PlanShift>) => { setConfirm(null); setForm((f) => ({ ...f, ...change })); };

  const check = (shift: PlanShift) => ({
    queryKey: ['shift-checks', companyId, draftOf(shift)],
    enabled: !!companyId && shift.personId > 0 && shift.locationId > 0,
    queryFn: () => planningService.check(companyId, [shift]),
  });
  const now = useQuery(check(form));
  const before = useQuery(check(original ?? initial));
  const conflicts = now.data?.shifts[0]?.conflicts ?? [];
  const blocked = conflicts.some((c) => c.blocking);

  const fixed = !!seats.data?.find((x) => x.locationId === original?.locationId)?.fixedSeats;
  const away = !!original && !!before.data?.shifts[0]?.conflicts.some((c) => c.code === 'away');
  const mustRefill = fixed && away;
  const published = original?.status === 'published' || original?.status === 'locked';
  const same = !!original && JSON.stringify(draftOf(form)) === JSON.stringify(draftOf(original));
  // Whether anybody can see it once saved, so whether there is somebody to tell.
  const seen = published || !!now.data?.publishesOnSave;

  const choosing = !original || looking || (mode === 'assistant' && away);
  const candidates = useQuery({
    queryKey: ['shift-candidates', companyId, draftOf({ ...form, personId: original?.personId ?? 0 })],
    enabled: !!companyId && form.locationId > 0 && mode === 'assistant' && choosing,
    queryFn: () => planningService.candidates(companyId, { ...form, personId: original?.personId ?? 0 }),
  });

  const name = (id: number) => names?.[id] ?? t('team.unknown');
  const site = sites?.find((x) => x.locationId === form.locationId);
  const flexible = !seats.data?.find((x) => x.locationId === form.locationId)?.fixedSeats;
  const weekStart = localDay(startOfWeek(new Date(`${initial.day}T12:00:00`)));
  const areaAt = (locationId: number) => history.filter((p) => p.locationId === locationId && p.areaId).pop()?.areaId ?? 0;
  const commonHours = useMemo(() => {
    const count = new Map<string, number>();
    for (const p of history) if (p.locationId === form.locationId && p.status !== 'void') count.set(`${p.start}|${p.end}`, (count.get(`${p.start}|${p.end}`) ?? 0) + 1);
    return [...count].sort((a, b) => b[1] - a[1]).slice(0, 3).map(([key]) => key.split('|'));
  }, [history, form.locationId]);

  const pickSite = (locationId: number) => set({
    locationId,
    areaId: locationId === original?.locationId ? original.areaId : areaAt(locationId),
    ...(!original && !typedHours && usualHours(history, locationId)),
  });
  const hours = (change: Partial<PlanShift>) => { setTypedHours(true); set(change); };

  const run = async (work: () => Promise<unknown>, done: string) => {
    setBusy(true);
    try {
      await work();
      await changed();
      toast.success(t(done));
      router.navigate(BACK as any);
    } catch (error: any) {
      toast.error(error?.code === 'seat_must_be_filled' ? t('plan.seat_must') : apiError(t, error, 'plan.not_saved'));
    } finally {
      setBusy(false);
    }
  };
  const save = (tell: boolean) => run(() => {
    const options: SaveOptions = { acceptWarnings: true, tell };
    const shift = original ? form : { ...form, areaId: form.areaId || areaAt(form.locationId) };
    return original ? planningService.update(companyId, original.scheduleId!, shift, options) : planningService.create(companyId, shift, options);
  }, 'plan.saved');
  const remove = (tell: boolean) => run(() => planningService.remove(companyId, original!.scheduleId!, { tell }), 'plan.removed');

  const told = (ids: number[]) => (now.data?.tellsPeople ?? before.data?.tellsPeople) === false
    ? t('plan.no_notices')
    : t('plan.who_told', { names: [...new Set(ids)].map(name).join(', ') });
  const notices = (now.data?.tellsPeople ?? before.data?.tellsPeople) !== false;
  const mayWrite = can(original ? 'schedules.update' : 'schedules.create');
  const ready = form.personId > 0 && !same && !blocked && !!now.data;

  const ask = (kind: 'save' | 'remove') => {
    const removing = kind === 'remove';
    const visible = removing ? published : seen;
    const go = removing ? remove : save;
    return (
      <Draft>
        {removing && <H2>{t(published ? 'plan.remove_published' : 'plan.remove_draft')}</H2>}
        {visible && <Fact note>{told(removing ? [original!.personId] : [original?.personId ?? form.personId, form.personId])}</Fact>}
        {visible && notices ? (
          <>
            <Button label={t(removing ? 'plan.remove_tell' : 'plan.save_tell')} onPress={() => go(true)} loading={busy} />
            <Button variant="secondary" label={t(removing ? 'plan.remove_quiet' : 'plan.save_quiet')} onPress={() => go(false)} disabled={busy} />
          </>
        ) : <Button label={t(removing ? 'plan.remove_only' : 'plan.save')} onPress={() => go(true)} loading={busy} />}
        <Button variant="ghost" label={t('plan.not_yet')} onPress={() => setConfirm(null)} disabled={busy} />
      </Draft>
    );
  };

  const saveLabel = seen ? 'plan.review' : conflicts.length && !blocked ? 'plan.save_anyway' : 'plan.save';

  return (
    <Page
      back={BACK}
      foot={mayWrite && !confirm ? <Button label={t(saveLabel)} onPress={() => (seen ? setConfirm('save') : save(true))} loading={busy} disabled={!ready} /> : undefined}
    >
      <Title title={t(original ? 'plan.change' : 'plan.new')} text={[form.personId ? name(form.personId) : null, site?.name].filter(Boolean).join(', ')} />
      {!!original && <View style={s.left}><Chip tone={published ? 'good' : 'draft'}>{t(published ? 'labels.status.published' : 'labels.status.draft')}</Chip></View>}
      {confirm ? ask(confirm) : (
        <>
          <H2>{t('plan.day')}</H2>
          <Choices>
            {Array.from({ length: 7 }, (_, i) => shiftDay(weekStart, i)).map((day) => {
              const date = requestDay(`${day}T00:00:00Z`);
              return <Choice key={day} label={`${formatWeekday(date)} ${date.getDate()}`} on={form.day === day} onPress={() => set({ day })} />;
            })}
          </Choices>

          <H2>{t('plan.site')}</H2>
          <Choices>
            {sites?.map((x) => <Choice key={x.locationId} label={x.name} on={form.locationId === x.locationId} onPress={() => pickSite(x.locationId)} />)}
          </Choices>
          {!!seats.data && (
            <View style={s.line}>
              <View style={s.grow}><Quiet>{t(flexible ? 'plan.seats_flexible' : 'plan.seats_fixed')}</Quiet></View>
              {can('locations.update') && (
                <Choice label={t('plan.seats_change')} on={false} onPress={async () => {
                  try { await planningService.setSeatRule(companyId, form.locationId, flexible); await seats.refetch(); }
                  catch (error) { toast.error(apiError(t, error, 'plan.not_saved')); }
                }} />
              )}
            </View>
          )}

          <H2>{t('plan.hours')}</H2>
          <Choices>
            {commonHours.map(([from, to]) => (
              <Choice key={`${from}|${to}`} label={hoursText(from, to)} on={form.start === from && form.end === to} onPress={() => hours({ start: from, end: to })} />
            ))}
          </Choices>
          <Choices>
            <TimeButton label={t('plan.from')} value={form.start} onChange={(value) => hours({ start: value })} />
            <TimeButton label={t('plan.to')} value={form.end} onChange={(value) => hours({ end: value })} />
          </Choices>
          {form.end <= form.start && <Fact note>{t('correct.next_day')} ({clockText(form.end)})</Fact>}

          <H2>{t('plan.person')}</H2>
          {form.personId > 0 && <Panel><H2>{name(form.personId)}</H2></Panel>}
          {mustRefill && form.personId === original!.personId && <Fact bad>{t('plan.seat_must')}</Fact>}
          <Conflicts conflicts={conflicts} />
          {!!original && !choosing && <Button variant="secondary" label={t('plan.find')} onPress={() => setLooking(true)} />}
          {choosing && mode === 'assistant' && (
            candidates.data?.length ? (
              <Rows>
                {candidates.data.map((c, i) => (
                  <Row
                    key={c.personId} title={c.name} done={c.personId === form.personId} chip={i === 0 ? t('plan.suggested') : null}
                    text={[c.workedHere ? t('plan.knows_site') : null, t('plan.week_hours', { hours: c.weekHours }), ...c.conflicts.map((x) => t(`plan.conflict_${x.code}`, { hours: x.hours ?? '', limit: x.limit ?? '', name: x.name ?? '', date: x.date?.slice(0, 10) ?? '' }))].filter(Boolean).join(' · ')}
                    onPress={() => set({ personId: c.personId })}
                  />
                ))}
              </Rows>
            ) : candidates.data ? <Quiet>{t('plan.nobody')}</Quiet> : candidates.isError ? <Quiet>{t('schedule.error')}</Quiet> : <ActivityIndicator color={colors.primary} />
          )}
          {choosing && mode === 'hand' && (
            <Choices>
              {workers?.map((p) => <Choice key={p.personId} label={p.name} on={form.personId === p.personId} onPress={() => set({ personId: p.personId })} />)}
            </Choices>
          )}
          {!!original && can('schedules.delete') && !mustRefill && <Button variant="ghost" label={t('plan.remove')} onPress={() => setConfirm('remove')} />}
        </>
      )}
    </Page>
  );
}

const s = StyleSheet.create({
  left: { alignSelf: 'flex-start' },
  line: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  grow: { flex: 1 },
});
