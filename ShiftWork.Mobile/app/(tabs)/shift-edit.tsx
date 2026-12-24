import { useMemo, useState } from 'react';
import { ActivityIndicator, StyleSheet, View } from 'react-native';
import { useQuery } from '@tanstack/react-query';
import { useLocalSearchParams, useRouter } from 'expo-router';
import { Chip, Draft, Fact, H2, Page, Panel, Quiet, Row, Rows, Title } from '@/components/kit';
import { candidateText, Choice, Choices, clockText, Conflicts, hoursText, PersonSearch, refusalText, TimeButton } from '@/components/planning';
import { Button } from '@/components/ui';
import { ShiftAnswers } from '@/components/planning/ShiftAnswers';
import { useAccess } from '@/hooks/useAccess';
import { usePeopleNames } from '@/hooks/useContent';
import { useOnce, usePlanningRules, useSeatRules, useShiftHistory, useShiftsChanged, useSites, useVisit, useWorkers } from '@/hooks/usePlanning';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { planningService, type SaveOptions } from '@/services/planning.service';
import { scheduleService } from '@/services/schedule.service';
import { shiftOfferService } from '@/services/shift-offer.service';
import { useAuthStore } from '@/store/authStore';
import { useModeStore } from '@/store/modeStore';
import { colors } from '@/styles/tokens';
import { apiError } from '@/utils/apiError';
import { formatWeekday, localDay } from '@/utils/date.utils';
import { requestDay, startOfWeek } from '@/utils/hours';
import { draftOf, endsAt, shiftDay, startsAt, toPlan, usualHours, type PlanShift } from '@/utils/shiftPlan';

const BACK = '/(tabs)/team';

export default function ShiftEditScreen() {
  const { t } = useTranslation();
  const { companyId } = useAuthStore();
  const params = useLocalSearchParams<{ id?: string; day?: string; site?: string; from?: string; to?: string; offer?: string }>();
  const id = params.id ? Number(params.id) : null;
  const saved = useQuery({
    queryKey: ['plan-history', companyId, 'one', id],
    enabled: !!companyId && id !== null,
    staleTime: 0,
    queryFn: async () => toPlan(await scheduleService.getScheduleById(companyId, id!)),
  });
  const day = saved.data?.day ?? params.day ?? localDay();
  const history = useShiftHistory(day);
  const sites = useSites();
  const visit = useVisit();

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
  const hours = params.from && params.to ? { start: params.from, end: params.to } : usualHours(history.data, locationId);
  const start: PlanShift = saved.data ?? { personId: 0, locationId, areaId: 0, day, ...hours };
  // Another shift starts with its own choices.
  return <Form key={`${id}|${params.day}|${params.site}|${params.from}|${params.offer}|${visit}`} offering={params.offer === '1'} givenHours={!!params.from} original={saved.data ?? null} initial={start} history={history.data} />;
}

/** The wall clock of the phone, to the five minutes before. */
const nowText = () => {
  const now = new Date();
  return `${String(now.getHours()).padStart(2, '0')}:${String(now.getMinutes() - (now.getMinutes() % 5)).padStart(2, '0')}`;
};
const wall = (value: string) => new Date(value.slice(0, -1));

function Form({ original, initial, history, givenHours, offering: asked }: { original: PlanShift | null; initial: PlanShift; history: PlanShift[]; givenHours: boolean; offering: boolean }) {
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
  const [typedHours, setTypedHours] = useState(givenHours);
  const [looking, setLooking] = useState(false);
  const [offering, setOffering] = useState(asked);
  const [picked, setPicked] = useState<number[]>([]);
  const [confirm, setConfirm] = useState<'save' | 'remove' | null>(null);
  const [busy, once] = useOnce();
  const [changingRule, setChangingRule] = useState(false);
  const rules = usePlanningRules();
  const set = (change: Partial<PlanShift>) => { setConfirm(null); setForm((f) => ({ ...f, ...change })); };

  const check = (shift: PlanShift) => ({
    queryKey: ['shift-checks', companyId, draftOf(shift)],
    enabled: !!companyId && shift.personId > 0 && shift.locationId > 0,
    gcTime: 0,
    queryFn: () => planningService.check(companyId, [shift]),
  });
  const now = useQuery(check(form));
  const before = useQuery(check(original ?? initial));
  const conflicts = now.data?.shifts[0]?.conflicts ?? [];
  const blocked = conflicts.some((c) => c.blocking);

  const fixed = !!seats.data?.find((x) => x.locationId === original?.locationId)?.fixedSeats;
  const away = !!original && !!before.data?.shifts[0]?.conflicts.some((c) => c.code === 'away' || c.code === 'inactive');
  const published = original?.status === 'published' || original?.status === 'locked';
  // A draft is never locked. Times are the site's wall clock, read on the phone's: the server has the last word.
  const ended = !!original && published && wall(endsAt(original)) <= new Date();
  const underWay = !!original && published && !ended && wall(startsAt(original)) <= new Date();
  const locked = original?.multiDay ? 'plan.multi_day' : null;
  // A draft has not filled a seat yet, and a past one cannot be filled any more.
  const mustRefill = fixed && away && published && !ended;
  const same = !!original && JSON.stringify(draftOf(form)) === JSON.stringify(draftOf(original));
  // Whether anybody can see it once saved, so whether there is somebody to tell.
  const seen = published || !!now.data?.publishesOnSave;

  const choosing = !original || ended || looking || (mode === 'assistant' && away);
  const mayOffer = !!original && published && !ended && !locked && can('replacement-requests.create') && can('replacement-requests.update');
  const several = offering && mayOffer;
  const candidates = useQuery({
    queryKey: ['shift-candidates', companyId, draftOf({ ...form, personId: original?.personId ?? 0 })],
    enabled: !!companyId && form.locationId > 0 && (several || (mode === 'assistant' && choosing && !locked && !ended)),
    gcTime: 0,
    queryFn: () => planningService.candidates(companyId, { ...form, personId: original?.personId ?? 0 }),
  });

  const answers = useQuery({
    queryKey: ['shift-offer-answers', companyId, original?.scheduleId],
    enabled: !!companyId && !!original && can('replacement-requests.read'),
    staleTime: 0,
    queryFn: () => shiftOfferService.forShift(companyId, original!.scheduleId!),
  });
  const saidNo = (personId: number) => !!answers.data?.offers.some((o) => o.personId === personId && o.answer === 'declined');
  const suggested = candidates.data?.find((c) => !c.conflicts.length && !saidNo(c.personId))?.personId;
  const name = (id: number) => names?.[id] ?? t('team.unknown');
  const site = sites?.find((x) => x.locationId === form.locationId);
  const flexible = !seats.data?.find((x) => x.locationId === form.locationId)?.fixedSeats;
  const weekStart = localDay(startOfWeek(new Date(`${initial.day}T12:00:00`), rules.data?.firstDayOfWeek));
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

  const run = (work: () => Promise<unknown>, done: string) => once(async () => {
    try {
      await work();
      await changed();
      toast.success(t(done));
      router.navigate(BACK as any);
    } catch (error) {
      toast.error(refusalText(t, error));
    }
  });
  const save = (tell: boolean) => run(() => {
    const options: SaveOptions = { acceptWarnings: true, tell };
    if (!original) return planningService.create(companyId, { ...form, areaId: form.areaId || areaAt(form.locationId) }, options);
    const changes = Object.fromEntries((['personId', 'locationId', 'day', 'start', 'end'] as const)
      .filter((field) => form[field] !== original[field]).map((field) => [field, form[field]]));
    return planningService.update(companyId, original.scheduleId!, changes, options);
  }, 'plan.saved');
  // What is over is voided, so that it stays on record.
  const remove = (tell: boolean) => (ended
    ? run(() => planningService.voidShift(companyId, original!.scheduleId!, { tell }), 'plan.voided')
    : run(() => planningService.remove(companyId, original!.scheduleId!, { tell }), 'plan.removed'));

  const settings = now.data ?? before.data ?? rules.data;
  const publishing = !published && !!(now.data ?? rules.data)?.publishesOnSave;
  /** Whom the server notifies: somebody new to the shift, and somebody whose shift moves or goes, are two settings. */
  const told = (removing: boolean) => {
    const tellsNew = settings?.tellsNew !== false;
    const tellsChanges = settings?.tellsChanges !== false;
    if (removing) return tellsChanges ? [original!.personId] : [];
    if (!published) return tellsNew ? [form.personId] : [];
    if (form.personId === original!.personId) return tellsChanges ? [form.personId] : [];
    return [...(tellsChanges ? [original!.personId] : []), ...(tellsNew ? [form.personId] : [])];
  };
  const mayWrite = can(original ? 'schedules.update' : 'schedules.create') && !locked;
  const empty = form.start === form.end && (!original || form.start !== original.start || form.end !== original.end);
  const ready = form.personId > 0 && !same && !empty && !blocked && !!now.data;

  const ask = (kind: 'save' | 'remove') => {
    const removing = kind === 'remove';
    const visible = removing ? published : seen;
    const go = removing ? remove : save;
    const people = visible ? told(removing) : [];
    const publishes = !removing && publishing;
    return (
      <Draft>
        {removing && <H2>{t(ended ? 'plan.void_published' : published ? 'plan.remove_published' : 'plan.remove_draft')}</H2>}
        {visible && <Fact note>{people.length ? t('plan.who_told', { names: people.map(name).join(', ') }) : t('plan.no_notices')}</Fact>}
        {people.length ? (
          <>
            <Button label={t(removing ? (ended ? 'plan.void_tell' : 'plan.remove_tell') : publishes ? 'plan.publish_tell' : 'plan.save_tell')} onPress={() => go(true)} loading={busy} />
            <Button variant="secondary" label={t(removing ? (ended ? 'plan.void_quiet' : 'plan.remove_quiet') : publishes ? 'plan.publish_quiet' : 'plan.save_quiet')} onPress={() => go(false)} disabled={busy} />
          </>
        ) : <Button label={t(removing ? (ended ? 'plan.void_only' : 'plan.remove_only') : publishes ? 'plan.publish_only' : 'plan.save')} onPress={() => go(true)} loading={busy} />}
        <Button variant="ghost" label={t('plan.not_yet')} onPress={() => setConfirm(null)} disabled={busy} />
      </Draft>
    );
  };

  const saveLabel = publishing ? 'plan.review_publish' : seen ? 'plan.review' : conflicts.length && !blocked ? 'plan.save_anyway' : 'plan.save';

  if (locked) {
    return (
      <Page back={BACK}>
        <Title title={name(form.personId)} text={[site?.name, hoursText(form.start, form.end)].filter(Boolean).join(', ')} />
        <Fact bad>{t(locked)}</Fact>
      </Page>
    );
  }

  if (several) {
    const send = () => once(async () => {
      try {
        const { offered, cannotAnswer = [] } = await shiftOfferService.offer(companyId, original.scheduleId!, picked);
        toast.success(t('offers.sent', { count: offered }));
        for (const reason of ['no_permission', 'no_app'] as const) {
          const names = cannotAnswer.filter((c) => c.reason === reason).map((c) => c.name);
          if (names.length) toast.error(t(`offers.${reason}`, { names: names.join(', ') }), 8000);
        }
        setOffering(false);
        setPicked([]);
        await changed();
      } catch (error) {
        toast.error(apiError(t, error, 'offers.not_sent'));
      }
    });
    return (
      <Page back={BACK} foot={<Button label={t('offers.send', { count: picked.length })} onPress={send} loading={busy} disabled={!picked.length} />}>
        <Title title={t('offers.offer_several')} text={[site?.name, hoursText(original.start, original.end)].filter(Boolean).join(', ')} />
        <Fact note>{t('offers.pick')}</Fact>
        {candidates.data?.length ? (
          <Rows>
            {candidates.data.map((c) => (
              <Row
                key={c.personId} title={c.name} checked={picked.includes(c.personId)} text={candidateText(t, c)}
                onPress={() => setPicked((ids) => (ids.includes(c.personId) ? ids.filter((x) => x !== c.personId) : [...ids, c.personId]))}
              />
            ))}
          </Rows>
        ) : candidates.data ? <Quiet>{t('plan.nobody')}</Quiet> : candidates.isError ? <Quiet>{t('schedule.error')}</Quiet> : <ActivityIndicator color={colors.primary} />}
        <Button variant="ghost" label={t('offers.cancel')} onPress={() => setOffering(false)} disabled={busy} />
      </Page>
    );
  }

  return (
    <Page
      back={BACK}
      foot={mayWrite && !confirm ? <Button label={t(saveLabel)} onPress={() => (seen ? setConfirm('save') : save(true))} loading={busy} disabled={!ready} /> : undefined}
    >
      <Title title={t(original ? 'plan.change' : 'plan.new')} text={[form.personId ? name(form.personId) : null, site?.name].filter(Boolean).join(', ')} />
      {!!original && <View style={s.left}><Chip tone={published ? 'good' : 'draft'}>{t(published ? 'labels.status.published' : 'labels.status.draft')}</Chip></View>}
      {confirm ? ask(confirm) : (
        <>
          {!!original && <ShiftAnswers shift={original} />}
          {ended && <Fact bad>{t('plan.ended')}</Fact>}
          {underWay && (
            <Draft>
              <Fact note>{t('plan.under_way')}</Fact>
              {can('schedules.create') && (
                <Button
                  variant="secondary" label={t('plan.add_rest')}
                  onPress={() => router.push({ pathname: '/(tabs)/shift-edit', params: { day: localDay(), site: original!.locationId, from: nowText(), to: original!.end } } as any)}
                />
              )}
            </Draft>
          )}
          {!ended && (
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
                <Choice label={t('plan.seats_change')} spoken={t('plan.seats_change_at', { site: site?.name ?? '' })} on={changingRule} onPress={() => setChangingRule((is) => !is)} />
              )}
            </View>
          )}
          {changingRule && (
            <Draft>
              <Fact note>{t(flexible ? 'plan.seats_to_fixed' : 'plan.seats_to_flexible', { site: site?.name ?? '' })}</Fact>
              <Button variant="secondary" label={t(flexible ? 'plan.seats_yes_fixed' : 'plan.seats_yes_flexible')} onPress={async () => {
                setChangingRule(false);
                try { await planningService.setSeatRule(companyId, form.locationId, flexible); await seats.refetch(); }
                catch (error) { toast.error(apiError(t, error, 'plan.not_saved')); }
              }} />
            </Draft>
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
          {empty && <Fact bad>{t('plan.same_times')}</Fact>}
          {form.end < form.start && <Fact note>{t('correct.next_day')} ({clockText(form.end)})</Fact>}

          </>
          )}

          <H2>{t('plan.person')}</H2>
          {form.personId > 0 && <Panel><H2>{name(form.personId)}</H2></Panel>}
          {mustRefill && !underWay && form.personId === original!.personId && <Fact bad>{t('plan.seat_must')}</Fact>}
          <Conflicts conflicts={conflicts} />
          {!!original && !choosing && <Button variant="secondary" label={t('plan.find')} onPress={() => setLooking(true)} />}
          {mayOffer && same && <Button variant="secondary" label={t('offers.offer_several')} onPress={() => setOffering(true)} />}
          {choosing && mode === 'assistant' && (
            candidates.data?.length ? (
              <Rows>
                {candidates.data.map((c) => (
                  <Row
                    key={c.personId} title={c.name} done={c.personId === form.personId} chip={c.personId === suggested ? t('plan.suggested') : null}
                    text={candidateText(t, c)}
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
          {choosing && <PersonSearch people={workers ?? []} onPick={(personId) => set({ personId })} />}
          {!!original && can(ended ? 'schedules.update' : 'schedules.delete') && !mustRefill && (
            <Button variant="ghost" label={t(ended ? 'plan.void' : 'plan.remove')} onPress={() => setConfirm('remove')} />
          )}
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
