import { useMemo, useState } from 'react';
import { ActivityIndicator, Pressable, StyleSheet, View } from 'react-native';
import { useQuery } from '@tanstack/react-query';
import { Ionicons } from '@expo/vector-icons';
import { useRouter } from 'expo-router';
import { Chip, Draft, Fact, H2, Page, Panel, Quiet, Row, Rows, Title } from '@/components/kit';
import { Conflicts, hoursText } from '@/components/planning';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { useAccess } from '@/hooks/useAccess';
import { usePeopleNames } from '@/hooks/useContent';
import { useSeatRules, useShiftHistory, useShiftsChanged } from '@/hooks/usePlanning';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { planningService, type ShiftCheck } from '@/services/planning.service';
import { scheduleService } from '@/services/schedule.service';
import { useAuthStore } from '@/store/authStore';
import { useModeStore } from '@/store/modeStore';
import { colors } from '@/styles/tokens';
import { apiError } from '@/utils/apiError';
import { formatDay, formatWeekday, localDay } from '@/utils/date.utils';
import { addDays, requestDay, startOfWeek } from '@/utils/hours';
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
  // Late in the week the one to prepare is the next.
  const [offset, setOffset] = useState(() => (new Date().getDay() >= 4 ? 7 : 0));
  const today = localDay();
  const week = useMemo(() => addDays(startOfWeek(new Date(`${today}T12:00:00`)), offset), [today, offset]);
  const [open, setOpen] = useState<string | null>(null);
  const [publishing, setPublishing] = useState(false);
  const [checking, setChecking] = useState(false);
  const [review, setReview] = useState<{ tells: boolean; shifts: { plan: PlanShift; check: ShiftCheck }[] } | null>(null);
  const from = localDay(week);
  const { data, isLoading, isError, isFetching, refetch } = useQuery({
    queryKey: ['team-week', companyId, from],
    enabled: !!companyId,
    // Two days more, for a night shift that ends in the next week.
    queryFn: async () => (await scheduleService.getTeamSchedules(companyId, from, localDay(addDays(week, 9))))
      .filter((s) => String(s.startDate).slice(0, 10) < localDay(addDays(week, 7))),
  });
  const days = useMemo(() => teamWeek(data ?? []), [data]);
  const drafts = days.filter((d) => d.drafts.length);

  const history = useShiftHistory(from);
  const lastWeek = useMemo(() => {
    const within = (start: string) => (p: PlanShift) => p.day >= start && p.day < shiftDay(start, 7);
    return copyWeek((history.data ?? []).filter(within(shiftDay(from, -7))), (history.data ?? []).filter(within(from))).length;
  }, [history.data, from]);

  // Nothing is sent from here: it shows what would stand in the way, and who would be told.
  const look = async () => {
    setChecking(true);
    try {
      const plans = drafts.flatMap((d) => d.drafts).map(toPlan);
      const result = await planningService.check(companyId, plans);
      setReview({ tells: result.tellsPeople, shifts: plans.map((plan, i) => ({ plan, check: result.shifts[i] })) });
    } catch (error) {
      toast.error(apiError(t, error, 'schedule.error'));
    }
    setChecking(false);
  };

  const fixed = (locationId: number) => !!seats.data?.find((x) => x.locationId === locationId)?.fixedSeats;
  const stays = ({ plan, check }: { plan: PlanShift; check: ShiftCheck }) =>
    check.conflicts.some((c) => c.blocking || (c.code === 'away' && fixed(plan.locationId)));
  const ready = review?.shifts.filter((x) => !stays(x)) ?? [];
  const waiting = (review?.shifts.length ?? 0) - ready.length;
  const name = (id: number) => names?.[id] ?? t('team.unknown');
  const one = (key: string, count: number) => t(count === 1 ? `${key}_one` : key, { count });

  const publish = async (tell: boolean) => {
    setPublishing(true);
    let failed = 0;
    // One at a time: the server checks each against the others.
    for (const { plan } of ready) {
      try { await planningService.update(companyId, plan.scheduleId!, { publish: true }, { acceptWarnings: true, tell }); } catch { failed++; }
    }
    await changed();
    setPublishing(false);
    setReview(null);
    if (failed) toast.error(t(failed === 1 ? 'team.failed_one' : 'team.failed', { count: failed }));
    else toast.success(one('plan.published', ready.length));
  };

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
          {shown && (
            <>
              <Rows>
                {(data ?? []).map(toPlan).filter((p) => p.day === d.day && p.status !== 'void').map((p) => (
                  <Row
                    key={p.scheduleId} title={name(p.personId)} chip={p.status === 'unpublished' ? t('labels.status.draft') : null}
                    text={[d.sites.length > 1 ? (data ?? []).find((x: any) => x.scheduleId === p.scheduleId)?.locationName : null, hoursText(p.start, p.end)].filter(Boolean).join(', ')}
                    onPress={can('schedules.update') ? () => edit({ id: p.scheduleId }) : undefined}
                  />
                ))}
              </Rows>
              {can('schedules.create') && <Button variant="secondary" label={t('plan.add')} onPress={() => edit({ day: d.day })} />}
            </>
          )}
        </View>
      </View>
    );
  };

  const arrow = (by: number, icon: 'chevron-back' | 'chevron-forward', label: string) => (
    <Pressable style={s.arrow} onPress={() => { setOpen(null); setReview(null); setOffset(offset + by); }} accessibilityRole="button" accessibilityLabel={label}>
      <Ionicons name={icon} size={22} color={colors.primary} />
    </Pressable>
  );
  const canPublish = can('schedules.update') && drafts.length > 0;
  const tells = !!review?.tells;
  const foot = review ? (
    <>
      {ready.length > 0 && (tells ? (
        <>
          <Button label={t('plan.publish_tell')} onPress={() => publish(true)} loading={publishing} />
          <Button variant="secondary" label={t('plan.publish_quiet')} onPress={() => publish(false)} disabled={publishing} />
        </>
      ) : <Button label={t('plan.publish_only')} onPress={() => publish(true)} loading={publishing} />)}
      <Button variant="ghost" label={t('plan.not_yet')} onPress={() => setReview(null)} disabled={publishing} />
    </>
  ) : canPublish ? <Button label={t(drafts.length === 1 ? 'team.publish_one' : 'team.publish', { count: drafts.length })} onPress={look} loading={checking} /> : undefined;
  const offer = can('schedules.create') && lastWeek > 0;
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
          {offer && mode === 'assistant' && (
            <Draft>
              <Fact note>{one('plan.last_week_offer', lastWeek)}</Fact>
              <Button variant="secondary" label={t('plan.see_proposal')} onPress={copy} />
            </Draft>
          )}
          <Quiet>{t(days.length === 0 ? 'team.empty' : drafts.length ? 'team.has_drafts' : 'team.all_published')}</Quiet>
          {days.map(card)}
          {can('schedules.create') && <Button variant="secondary" label={t('plan.add')} onPress={() => edit({ day: today > from && today < shiftDay(from, 7) ? today : from })} />}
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
