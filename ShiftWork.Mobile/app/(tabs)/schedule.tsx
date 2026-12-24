import { useCallback, useMemo, useRef, useState } from 'react';
import { ActivityIndicator, Pressable, StyleSheet, View } from 'react-native';
import { useFocusEffect, useRouter } from 'expo-router';
import { Ionicons } from '@expo/vector-icons';
import { H2, Page, Quiet, Row, Rows, Title } from '@/components/kit';
import { numberText } from '@/components/planning';
import { useMyHours } from '@/hooks/useMyHours';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { useAccess } from '@/hooks/useAccess';
import { useMyLeave } from '@/hooks/useMyLeave';
import { useCompanyTimeZone, useLocationNames } from '@/hooks/queries';
import { useScheduleData } from '@/hooks/useScheduleData';
import { useTranslation } from '@/i18n';
import { useAuthStore } from '@/store/authStore';
import { colors } from '@/styles/tokens';
import type { ScheduleShiftDto } from '@/types/api';
import { formatScheduleTime, formatWeekday, localDay } from '@/utils/date.utils';
import { addDays, startOfWeek } from '@/utils/hours';
import { labelOf } from '@/utils/labels';
import { isDraft, shiftKey } from '@/utils/shift.utils';
import { leaveOn, offHours, offOf, type Leave } from '@/utils/timeOff';

/** Schedules carry the wall clock of the site written as UTC. */
const siteDay = (date: Date | string) => { const d = new Date(date); return new Date(d.getUTCFullYear(), d.getUTCMonth(), d.getUTCDate()); };
const hoursOf = (s: ScheduleShiftDto) => (new Date(s.endDate).getTime() - new Date(s.startDate).getTime()) / 3_600_000;

export default function ScheduleScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const { companyId, personId } = useAuthStore();
  const { manages } = useAccess();
  const [month, setMonth] = useState(false);
  const zone = useCompanyTimeZone(companyId) ?? undefined;
  const today = localDay();
  const week = useMemo(() => startOfWeek(new Date(`${today}T12:00:00`)), [today]);
  const next = addDays(week, 7);
  const end = month ? addDays(week, 35) : addDays(week, 14);
  const { isOnline, loading, error, shifts, refresh } = useScheduleData(companyId, personId, week, end);
  // The tab stays open: a shift accepted since the last look has to be here.
  const returned = useRef(false);
  useFocusEffect(useCallback(() => {
    if (returned.current) refresh();
    returned.current = true;
  }, []));
  // A draft can still change, so it isn't shown until the manager publishes it.
  const mine = shifts.filter((s) => !isDraft(s));
  const names = useLocationNames(companyId, mine.filter((s) => !s.locationName).map((s) => s.locationId));
  const leaves = useMyLeave();
  const done = useMyHours().week;
  /** The shifts of those days, and the days off that have none, in order of date. */
  const between = (from: Date, to: Date) => {
    const found: { at: number; shift?: ScheduleShiftDto; leave?: Leave }[] = mine
      .filter((s) => siteDay(s.startDate) >= from && siteDay(s.startDate) < to)
      .map((shift) => ({ at: new Date(shift.startDate).getTime(), shift }));
    const taken = new Set(found.map((x) => String(x.shift!.startDate).slice(0, 10)));
    for (let date = from; date < to; date = addDays(date, 1)) {
      const day = localDay(date);
      const leave = taken.has(day) ? undefined : leaveOn(leaves, day)[0];
      if (leave) found.push({ at: Date.parse(`${day}T00:00:00Z`), leave });
    }
    return found.sort((a, b) => a.at - b.at);
  };
  const now = between(week, next);
  const later = between(next, end);
  const worked = now.reduce((sum, x) => sum + (x.shift ? hoursOf(x.shift) - offOf(x.shift, leaves).hours : 0), 0);
  const dated = (date: Date) => <Text style={st.date}>{formatWeekday(date)} {date.getDate()}</Text>;
  const free = (leave: Leave) => {
    // A PTO leave is called the same as the row, so it isn't said twice.
    const type = labelOf(t, 'time_off_type', leave.type);
    const more = leave.from !== undefined ? offHours(t, leave) : type === t('schedule.time_off') ? null : type;
    return (
      <View style={st.text}>
        <Text style={st.site}>{t('schedule.time_off')}</Text>
        {!!more && <Text style={st.time}>{more}</Text>}
      </View>
    );
  };
  const offDay = (leave: Leave, at: number) => (
    <View key={`leave-${at}`} style={[st.day, st.off]}>
      {dated(siteDay(new Date(at)))}
      {free(leave)}
    </View>
  );

  const day = (s: ScheduleShiftDto) => {
    const off = offOf(s, leaves);
    const site = s.locationName ?? names[s.locationId] ?? '';
    const date = siteDay(s.startDate);
    return (
      <Pressable
        key={shiftKey(s)}
        style={({ pressed }) => [st.day, off.full && st.off, pressed && st.pressed]}
        accessibilityRole="button"
        onPress={() => router.navigate({ pathname: '/(tabs)/shift', params: { id: String(s.scheduleId), start: String(s.startDate), end: String(s.endDate), siteId: String(s.locationId ?? ''), site, notes: s.notes ?? '' } } as any)}
      >
        {dated(date)}
        {off.full ? free(off.leave!) : (
          <View style={st.text}>
            <Text style={st.site}>{site || t('schedule.shift')}</Text>
            <Text style={st.time}>{t('schedule.from_to', { from: formatScheduleTime(s.startDate, zone), to: formatScheduleTime(s.endDate, zone) })}</Text>
            {!!off.leave && <Text style={st.time}>{offHours(t, off.leave)}</Text>}
          </View>
        )}
        <Ionicons name="chevron-forward" size={18} color={colors.muted} />
      </Pressable>
    );
  };

  return (
    <Page back={manages ? '/(tabs)/dashboard' : undefined} refreshing={false} onRefresh={refresh}>
      <Title title={t('schedule.mine')} text={loading ? t('common.loading') : t('schedule.confirmed', { hours: Math.round(worked * 10) / 10 })} />
      {!!done && <Rows><Row icon="time-outline" title={t('my_hours.this_week', { hours: numberText(done.worked) })} onPress={() => router.navigate('/(tabs)/my-hours' as any)} /></Rows>}
      {!isOnline && <Quiet>{t('schedule.offline_cached')}</Quiet>}
      {!!error && <Quiet>{t('schedule.error')}</Quiet>}
      {loading && !mine.length && !now.length ? <ActivityIndicator color={colors.primary} /> : (
        <>
          {!error && now.length === 0 && <Quiet>{t('schedule.none_week')}</Quiet>}
          {now.length > 0 && <View style={st.list}>{now.map((x) => (x.shift ? day(x.shift) : offDay(x.leave!, x.at)))}</View>}
          <H2>{t(month ? 'schedule.next_weeks' : 'schedule.next_week')}</H2>
          {later.length > 0 ? <View style={st.list}>{later.map((x) => (x.shift ? day(x.shift) : offDay(x.leave!, x.at)))}</View> : <Quiet>{t('schedule.not_published')}</Quiet>}
        </>
      )}
      <Button variant="secondary" label={t(month ? 'schedule.see_less' : 'schedule.see_month')} onPress={() => setMonth(!month)} />
    </Page>
  );
}

const st = StyleSheet.create({
  list: { gap: 12 },
  day: { flexDirection: 'row', alignItems: 'center', gap: 14, minHeight: 64, paddingHorizontal: 14, paddingVertical: 9, borderWidth: 1, borderColor: colors.publishedLine, borderRadius: 12, backgroundColor: colors.successLight },
  off: { borderColor: colors.inputLine, backgroundColor: colors.surface },
  pressed: { opacity: 0.8 },
  date: { minWidth: 56, fontSize: 16, fontWeight: '600', color: colors.text, textTransform: 'capitalize' },
  text: { flex: 1 },
  site: { fontSize: 16, fontWeight: '600', color: colors.text },
  time: { fontSize: 14, color: colors.textSecondary },
});
