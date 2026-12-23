import { useMemo, useState } from 'react';
import { ActivityIndicator, Pressable, StyleSheet, View } from 'react-native';
import { useQuery } from '@tanstack/react-query';
import { Ionicons } from '@expo/vector-icons';
import { useRouter } from 'expo-router';
import { Chip, Draft, Fact, H2, Page, Panel, Quiet, Row, Rows, Title } from '@/components/kit';
import { Conflicts, hoursText, refusalText } from '@/components/planning';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { useAccess } from '@/hooks/useAccess';
import { usePeopleNames } from '@/hooks/useContent';
import { useOnce, usePlanningRules, useSeatRules, useShiftHistory, useShiftsChanged, useSites } from '@/hooks/usePlanning';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { planningService, type ShiftCheck } from '@/services/planning.service';
import { scheduleService } from '@/services/schedule.service';
import { useAuthStore } from '@/store/authStore';
import { useModeStore } from '@/store/modeStore';
import { colors } from '@/styles/tokens';
import { apiError } from '@/utils/apiError';
import { formatDay, formatWeekday, localDay } from '@/utils/date.utils';
import { addDays, dayOfWeek, requestDay, startOfWeek } from '@/utils/hours';
import { copyWeek, shiftDay, toPlan, type PlanShift } from '@/utils/shiftPlan';
import { teamWeek, type TeamDay } from '@/utils/team';

export default function TeamScreen() {
  const { t } = useTranslation();
  const toast = useToast();
  const router = useRouter();
  const changed = useShiftsChanged();
  const mode = useModeStore((m) => m.mode);
  const seats = useSeatRules();
  const { companyId } = useAuthStore();
  const { can } = useAccess();
  const { data: names } = usePeopleNames();
  const sites = useSites();
  const rules = usePlanningRules();
  const firstDay = rules.data?.firstDayOfWeek;
  const today = localDay();
  const thisWeek = startOfWeek(new Date(`${today}T12:00:00`), firstDay);
  // Late in the week the one to prepare is the next; the arrows move from there.
  const [moved, setMoved] = useState(0);
  const offset = moved + (dayOfWeek(new Date(`${today}T12:00:00`), firstDay) >= 4 ? 7 : 0);
  const week = addDays(thisWeek, offset);
  const past = offset < 0;
  const [open, setOpen] = useState<string | null>(null);
  const [publishing, once] = useOnce();
  const [checking, setChecking] = useState(false);
  const [review, setReview] = useState<{ tells: boolean; shifts: { plan: PlanShift; check: ShiftCheck }[] } | null>(null);
  const [left, setLeft] = useState<{ failed: { plan: PlanShift; why: string }[]; changed: number; skipped: number } | null>(null);
  const from = localDay(week);
  const { data, isLoading, isError, isFetching, refetch } = useQuery({
    queryKey: ['team-week', companyId, from],
    enabled: !!companyId,
    // Two days more, for a night shift that ends in the next week.
    queryFn: async () => (await scheduleService.getTeamSchedules(companyId, from, localDay(addDays(week, 9))))
      .filter((s) => String(s.startDate).slice(0, 10) < localDay(addDays(week, 7))),
  });
  const days = useMemo(() => teamWeek(data ?? []), [data]);
  const planned = useMemo(() => (data ?? []).map(toPlan), [data]);
  const visible = planned.filter((p) => (p.status === 'published' || p.status === 'locked') && !p.multiDay);
  // A published shift can stop being covered later: its person goes off sick, asks for the day or leaves.
  const cover = useQuery({
    queryKey: ['shift-checks', companyId, 'cover', visible.map((p) => `${p.scheduleId}|${p.personId}|${p.day}|${p.start}|${p.end}`)],
    enabled: !!companyId && !past && visible.length > 0 && (can('schedules.create') || can('schedules.update')),
    gcTime: 0,
    queryFn: () => planningService.check(companyId, visible),
  });
  const uncovered = new Set(visible
    .filter((_, i) => cover.data?.shifts[i]?.conflicts.some((c) => c.code === 'away' || c.code === 'inactive'))
    .map((p) => p.scheduleId));
  const drafts = days.filter((d) => d.drafts.length);

  const history = useShiftHistory(from);
  const lastWeek = useMemo(() => {
    const within = (start: string) => (p: PlanShift) => p.day >= start && p.day < shiftDay(start, 7);
    return copyWeek((history.data ?? []).filter(within(shiftDay(from, -7))), (history.data ?? []).filter(within(from))).length;
  }, [history.data, from]);

  // Nothing is sent from here: it shows what would stand in the way, and who would be told.
  const look = async () => {
    setChecking(true);
    setLeft(null);
    try {
      const plans = drafts.flatMap((d) => d.drafts).map(toPlan);
      const result = await planningService.check(companyId, plans);
      setReview({ tells: result.tellsNew, shifts: plans.map((plan, i) => ({ plan, check: result.shifts[i] })) });
    } catch (error) {
      toast.error(apiError(t, error, 'schedule.error'));
    }
    setChecking(false);
  };

  const fixed = (locationId: number) => !!seats.data?.find((x) => x.locationId === locationId)?.fixedSeats;
  const stays = ({ plan, check }: { plan: PlanShift; check: ShiftCheck }) =>
    // A rule the saved draft already breaks is shown, not enforced: the server publishes it. An empty fixed seat it does not.
    check.conflicts.some((c) => c.code === 'unknown_person' || ((c.code === 'away' || c.code === 'inactive') && fixed(plan.locationId)));
  const ready = review?.shifts.filter((x) => !stays(x)) ?? [];
  const waiting = (review?.shifts.length ?? 0) - ready.length;
  const name = (id: number) => names?.[id] ?? t('team.unknown');
  const one = (key: string, count: number) => t(count === 1 ? `${key}_one` : key, { count });
  const dayText = (day: string) => `${formatWeekday(requestDay(day))} ${requestDay(day).getDate()}`;
  const where = [...new Set(ready.map((x) => sites.data?.find((site) => site.locationId === x.plan.locationId)?.name).filter(Boolean))].join(', ');

  const publish = (tell: boolean) => once(async () => {
    const result = { failed: [] as { plan: PlanShift; why: string }[], changed: 0, skipped: 0 };
    let done = 0;
    // One at a time: the server checks each against the others.
    for (const { plan } of ready) {
      try {
        const outcome = await planningService.update(companyId, plan.scheduleId!, { publish: true, reviewed: plan }, { acceptWarnings: true, tell });
        if (outcome === 'done') done++;
        else result[outcome]++;
      } catch (error) {
        result.failed.push({ plan, why: refusalText(t, error) });
      }
    }
    await changed();
    setReview(null);
    setLeft(result.failed.length || result.changed || result.skipped ? result : null);
    if (done) toast.success(one('plan.published', done));
  });

  const edit = (params: { id?: number; day?: string }) => router.push({ pathname: '/(tabs)/shift-edit', params } as any);

  const card = (d: TeamDay) => {
    const date = requestDay(`${d.day}T00:00:00Z`);
    const draft = d.drafts.length > 0;
    const shown = open === d.day;
    return (
      <View key={d.day} style={[s.day, draft ? s.draft : s.done]}>
        <View style={[s.edge, { backgroundColor: draft ? colors.draftStripe : colors.success }]} />
        <View style={s.body}>
          <Pressable style={s.head} onPress={() => setOpen(shown ? null : d.day)} accessibilityRole="button" accessibilityState={{ expanded: shown }}>
            <View style={s.line}><Text style={s.date}>{formatWeekday(date)} {date.getDate()}</Text><Chip tone={draft ? 'draft' : 'good'}>{t(draft ? 'labels.status.draft' : 'labels.status.published')}</Chip></View>
            {d.sites.map((site) => (
              <View key={site.name} style={s.line}><Text style={s.site}>{site.name || t('team.no_site')}</Text><Text style={s.count}>{t(site.people.length === 1 ? 'team.person' : 'team.people', { count: site.people.length })}</Text></View>
            ))}
          </Pressable>
          {planned.filter((p) => p.day === d.day && uncovered.has(p.scheduleId)).map((p) => (
            <Fact key={p.scheduleId} bad>{t('plan.needs_cover_of', { name: name(p.personId) })}</Fact>
          ))}
          {shown && (
            <>
              <Rows>
                {planned.filter((p) => p.day === d.day && p.status !== 'void').map((p) => (
                  <Row
                    key={p.scheduleId} title={name(p.personId)}
                    chip={uncovered.has(p.scheduleId) ? t('plan.needs_cover') : p.status === 'unpublished' ? t('labels.status.draft') : null}
                    text={[d.sites.length > 1 ? (data ?? []).find((x: any) => x.scheduleId === p.scheduleId)?.locationName : null, hoursText(p.start, p.end)].filter(Boolean).join(', ')}
                    onPress={can('schedules.update') ? () => edit({ id: p.scheduleId }) : undefined}
                  />
                ))}
              </Rows>
              {!past && can('schedules.create') && <Button variant="secondary" label={t('plan.add')} onPress={() => edit({ day: d.day })} />}
            </>
          )}
        </View>
      </View>
    );
  };

  const arrow = (by: number, icon: 'chevron-back' | 'chevron-forward', label: string) => (
    <Pressable style={s.arrow} onPress={() => { setOpen(null); setReview(null); setLeft(null); setMoved(moved + by); }} accessibilityRole="button" accessibilityLabel={label}>
      <Ionicons name={icon} size={22} color={colors.primary} />
    </Pressable>
  );
  const canPublish = !past && can('schedules.update') && drafts.length > 0;
  const tells = !!review?.tells;
  const foot = review ? (
    <>
      {ready.length > 0 && (tells ? (
        <>
          <Button label={!where ? t('plan.publish_tell') : t(ready.length === 1 ? 'plan.publish_tell_at_one' : 'plan.publish_tell_at', { count: ready.length, sites: where })} onPress={() => publish(true)} loading={publishing} />
          <Button variant="secondary" label={t('plan.publish_quiet')} onPress={() => publish(false)} disabled={publishing} />
        </>
      ) : <Button label={!where ? t('plan.publish_only') : t(ready.length === 1 ? 'plan.publish_at_one' : 'plan.publish_at', { count: ready.length, sites: where })} onPress={() => publish(true)} loading={publishing} />)}
      <Button variant="ghost" label={t('plan.not_yet')} onPress={() => setReview(null)} disabled={publishing} />
    </>
  ) : canPublish ? <Button label={t(drafts.length === 1 ? 'team.publish_one' : 'team.publish', { count: drafts.length })} onPress={look} loading={checking} /> : undefined;
  const offer = !past && can('schedules.create') && lastWeek > 0;
  const copy = () => router.push({ pathname: '/(tabs)/plan-week', params: { week: from } } as any);
  return (
    <Page refreshing={isFetching && !isLoading} onRefresh={refetch} foot={foot}>
      <View style={s.line}>
        <View style={{ flex: 1 }}>
          <Title title={t('team.title')} text={t('decide.days', { from: formatDay(week), to: formatDay(addDays(week, 6)) })} />
        </View>
        {arrow(-7, 'chevron-back', t('team.week_before'))}
        {arrow(7, 'chevron-forward', t('team.week_after'))}
      </View>
      {review ? (
        <>
          <H2>{t('plan.publish_title')}</H2>
          <Draft>
            {ready.length ? <Fact note>{one('plan.publish_count', ready.length)}</Fact> : <Fact bad>{t('plan.publish_nothing')}</Fact>}
            {ready.length > 0 && <Fact note>{tells ? t('plan.who_told', { names: [...new Set(ready.map((x) => name(x.plan.personId)))].join(', ') }) : t('plan.no_notices')}</Fact>}
            {waiting > 0 && <Fact bad>{one('plan.publish_held', waiting)}</Fact>}
          </Draft>
          {review.shifts.filter((x) => x.check.conflicts.length).map(({ plan, check }) => {
            const date = requestDay(plan.day);
            return (
              <Panel key={plan.scheduleId}>
                <H2>{`${name(plan.personId)} · ${formatWeekday(date)} ${date.getDate()}`}</H2>
                <Conflicts conflicts={check.conflicts} />
                <Button variant="secondary" label={t('plan.change')} onPress={() => { setReview(null); edit({ id: plan.scheduleId }); }} />
              </Panel>
            );
          })}
        </>
      ) : isLoading ? <ActivityIndicator color={colors.primary} /> : isError ? <Quiet>{t('schedule.error')}</Quiet> : (
        <>
          {left && (
            <Panel>
              {left.failed.length > 0 && <H2>{t('plan.not_published_title')}</H2>}
              {left.failed.map(({ plan, why }) => <Fact key={plan.scheduleId} bad>{`${name(plan.personId)} · ${dayText(plan.day)}: ${why}`}</Fact>)}
              {left.changed > 0 && <Fact bad>{one('plan.publish_changed', left.changed)}</Fact>}
              {left.skipped > 0 && <Fact note>{one('plan.publish_skipped', left.skipped)}</Fact>}
            </Panel>
          )}
          {past && <Quiet>{t('plan.past_week')}</Quiet>}
          {offer && mode === 'assistant' && (
            <Draft>
              <Fact note>{one('plan.last_week_offer', lastWeek)}</Fact>
              <Button variant="secondary" label={t('plan.see_proposal')} onPress={copy} />
            </Draft>
          )}
          <Quiet>{t(days.length === 0 ? 'team.empty' : drafts.length ? 'team.has_drafts' : 'team.all_published')}</Quiet>
          {days.map(card)}
          {!past && can('schedules.create') && <Button variant="secondary" label={t('plan.add')} onPress={() => edit({ day: today > from && today < shiftDay(from, 7) ? today : from })} />}
          {offer && mode === 'hand' && <Button variant="ghost" label={t('plan.last_week')} onPress={copy} />}
        </>
      )}
    </Page>
  );
}

const s = StyleSheet.create({
  line: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', gap: 8 },
  arrow: { width: 48, height: 48, alignItems: 'center', justifyContent: 'center', borderWidth: 1, borderColor: colors.primary, borderRadius: 8, backgroundColor: colors.surface },
  day: { flexDirection: 'row', borderWidth: 1, borderRadius: 12, overflow: 'hidden', backgroundColor: colors.surface },
  draft: { borderStyle: 'dashed', borderColor: colors.draftLine },
  done: { borderStyle: 'solid', borderColor: colors.publishedLine },
  edge: { width: 10 },
  body: { flex: 1, paddingHorizontal: 12, paddingVertical: 11, gap: 6 },
  head: { minHeight: 48, gap: 6 },
  date: { fontSize: 16, fontWeight: '600', color: colors.text, textTransform: 'capitalize' },
  site: { flex: 1, fontSize: 15, color: colors.text },
  count: { fontSize: 15, fontWeight: '600', color: colors.successText },
});
