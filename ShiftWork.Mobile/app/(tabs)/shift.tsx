import { Linking, View } from 'react-native';
import { useLocalSearchParams, useRouter } from 'expo-router';
import { useQuery } from '@tanstack/react-query';
import { Fact, H2, Page, Panel, Row, Rows, Title } from '@/components/kit';
import { Button } from '@/components/ui';
import { useCompanyTimeZone, useLocationDetails } from '@/hooks/queries';
import { useMyLeave } from '@/hooks/useMyLeave';
import { usePeopleNames } from '@/hooks/useContent';
import { useTranslation } from '@/i18n';
import { scheduleService } from '@/services/schedule.service';
import { useAuthStore } from '@/store/authStore';
import { formatDay, formatScheduleTime, localDay } from '@/utils/date.utils';
import { addDays } from '@/utils/hours';
import { labelOf } from '@/utils/labels';
import { isDraft } from '@/utils/shift.utils';
import { offHours, offOf } from '@/utils/timeOff';

export default function ShiftScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const { companyId, personId } = useAuthStore();
  const p = useLocalSearchParams<{ id: string; start: string; end: string; siteId: string; site: string; notes: string }>();
  const zone = useCompanyTimeZone(companyId) ?? undefined;
  const { data: site } = useLocationDetails(companyId, p.siteId || null);
  const { data: names } = usePeopleNames();
  const day = (p.start ?? '').slice(0, 10);
  const { data: others = [] } = useQuery({
    queryKey: ['shift-crew', companyId, p.siteId, day],
    enabled: !!p.siteId && !!day,
    queryFn: async () => {
      const [y, m, d] = day.split('-').map(Number);
      const found = (await scheduleService.getTeamSchedules(companyId, day, localDay(addDays(new Date(y, m - 1, d), 2)), Number(p.siteId)))
        .filter((s) => String(s.startDate).slice(0, 10) === day);
      return [...new Set(found.filter((s) => !isDraft(s)).map((s) => s.personId))];
    },
  });
  const leaves = useMyLeave();
  const crew = others.filter((id) => id !== personId).map((id) => names?.[id]).filter((n): n is string => !!n).sort();
  if (!p.start) return <Page back="/(tabs)/schedule"><Title title={t('schedule.shift')} /></Page>;

  const [y, m, d] = day.split('-').map(Number);
  const date = new Date(y, m - 1, d);
  const address = [site?.address, site?.city, site?.state].filter(Boolean).join(', ');
  const off = offOf({ startDate: p.start, endDate: p.end }, leaves);
  const where = address || (site?.latitude && site?.longitude ? `${site.latitude},${site.longitude}` : '');
  return (
    <Page back="/(tabs)/schedule">
      <Title title={formatDay(date)} text={t('schedule.from_to', { from: formatScheduleTime(p.start, zone), to: formatScheduleTime(p.end, zone) })} />
      {!!off.leave && <Fact note>{off.full ? t('schedule.shift_off', { type: labelOf(t, 'time_off_type', off.leave.type).toLowerCase() }) : offHours(t, off.leave)}</Fact>}
      <Panel>
        <View style={{ marginHorizontal: -16, marginVertical: -8 }}><Row icon="location-outline" title={p.site || t('schedule.shift')} text={address || null} /></View>
        {!!p.notes && <Fact>{p.notes}</Fact>}
        {!!where && <Button variant="secondary" label={t('schedule.directions')} onPress={() => Linking.openURL(`https://www.google.com/maps/dir/?api=1&destination=${encodeURIComponent(where)}`)} />}
      </Panel>
      {crew.length > 0 && (
        <>
          <H2>{t('schedule.with')}</H2>
          <Rows>{crew.map((name) => <Row key={name} icon="person-outline" title={name} />)}</Rows>
        </>
      )}
      {!off.full && localDay(date) >= localDay() && (
        <Button variant="secondary" label={t('schedule.cant')} onPress={() => router.navigate({ pathname: '/(tabs)/ask', params: { q: t('schedule.cant_words', { day: formatDay(date) }), day, at: String(Date.now()) } } as any)} />
      )}
    </Page>
  );
}
