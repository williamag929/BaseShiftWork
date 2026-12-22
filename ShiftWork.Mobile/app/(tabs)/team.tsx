import { useMemo, useState } from 'react';
import { ActivityIndicator, Pressable, StyleSheet, View } from 'react-native';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Ionicons } from '@expo/vector-icons';
import { Chip, Page, Quiet, Title } from '@/components/kit';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { useAccess } from '@/hooks/useAccess';
import { usePeopleNames } from '@/hooks/useContent';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { scheduleService } from '@/services/schedule.service';
import { useAuthStore } from '@/store/authStore';
import { colors } from '@/styles/tokens';
import { formatDay, formatWeekday, localDay } from '@/utils/date.utils';
import { addDays, requestDay, startOfWeek } from '@/utils/hours';
import { teamWeek, type TeamDay } from '@/utils/team';

export default function TeamScreen() {
  const { t } = useTranslation();
  const toast = useToast();
  const client = useQueryClient();
  const { companyId } = useAuthStore();
  const { can } = useAccess();
  const { data: names } = usePeopleNames();
  // Late in the week the one to prepare is the next.
  const [offset, setOffset] = useState(() => (new Date().getDay() >= 4 ? 7 : 0));
  const today = localDay();
  const week = useMemo(() => addDays(startOfWeek(new Date(`${today}T12:00:00`)), offset), [today, offset]);
  const [open, setOpen] = useState<string | null>(null);
  const [publishing, setPublishing] = useState(false);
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

  const publish = async () => {
    setPublishing(true);
    let failed = 0;
    // One at a time: the server checks each against the others.
    for (const s of drafts.flatMap((d) => d.drafts)) {
      try { await scheduleService.publish(companyId, s.scheduleId); } catch { failed++; }
    }
    await client.invalidateQueries({ queryKey: ['team-week'] });
    setPublishing(false);
    if (failed) toast.error(t(failed === 1 ? 'team.failed_one' : 'team.failed', { count: failed }));
    else toast.success(t(drafts.length === 1 ? 'team.published_one' : 'team.published_days', { count: drafts.length }));
  };

  const card = (d: TeamDay) => {
    const date = requestDay(`${d.day}T00:00:00Z`);
    const draft = d.drafts.length > 0;
    const shown = open === d.day;
    return (
      <Pressable key={d.day} style={[s.day, draft ? s.draft : s.done]} onPress={() => setOpen(shown ? null : d.day)} accessibilityRole="button" accessibilityState={{ expanded: shown }}>
        <View style={[s.edge, { backgroundColor: draft ? colors.draftStripe : colors.success }]} />
        <View style={s.body}>
          <View style={s.line}><Text style={s.date}>{formatWeekday(date)} {date.getDate()}</Text><Chip tone={draft ? 'draft' : 'good'}>{t(draft ? 'labels.status.draft' : 'labels.status.published')}</Chip></View>
          {d.sites.map((site) => (
            <View key={site.name}>
              <View style={s.line}><Text style={s.site}>{site.name || t('team.no_site')}</Text><Text style={s.count}>{t(site.people.length === 1 ? 'team.person' : 'team.people', { count: site.people.length })}</Text></View>
              {shown && <Text style={s.names}>{site.people.map((id) => names?.[id] ?? t('team.unknown')).join(', ')}</Text>}
            </View>
          ))}
        </View>
      </Pressable>
    );
  };

  const arrow = (by: number, icon: 'chevron-back' | 'chevron-forward', label: string) => (
    <Pressable style={s.arrow} onPress={() => { setOpen(null); setOffset(offset + by); }} accessibilityRole="button" accessibilityLabel={label}>
      <Ionicons name={icon} size={22} color={colors.primary} />
    </Pressable>
  );
  const canPublish = can('schedules.update') && drafts.length > 0;
  return (
    <Page
      refreshing={isFetching && !isLoading} onRefresh={refetch}
      foot={canPublish ? <Button label={t(drafts.length === 1 ? 'team.publish_one' : 'team.publish', { count: drafts.length })} onPress={publish} loading={publishing} /> : undefined}
    >
      <View style={s.line}>
        <View style={{ flex: 1 }}>
          <Title title={t('team.title')} text={t('decide.days', { from: formatDay(week), to: formatDay(addDays(week, 6)) })} />
        </View>
        {arrow(-7, 'chevron-back', t('team.week_before'))}
        {arrow(7, 'chevron-forward', t('team.week_after'))}
      </View>
      {isLoading ? <ActivityIndicator color={colors.primary} /> : isError ? <Quiet>{t('schedule.error')}</Quiet> : days.length === 0 ? <Quiet>{t('team.empty')}</Quiet> : (
        <>
          <Quiet>{t(drafts.length ? 'team.has_drafts' : 'team.all_published')}</Quiet>
          {days.map(card)}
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
  date: { fontSize: 16, fontWeight: '600', color: colors.text, textTransform: 'capitalize' },
  site: { flex: 1, fontSize: 15, color: colors.text },
  count: { fontSize: 15, fontWeight: '600', color: colors.successText },
  names: { fontSize: 14, lineHeight: 20, color: colors.muted },
});
