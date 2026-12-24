import { useState } from 'react';
import { ActivityIndicator, StyleSheet, View } from 'react-native';
import { Chip, type ChipTone, H2, Page, Panel, Quiet, Title } from '@/components/kit';
import { numberText } from '@/components/planning';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { useMyHours } from '@/hooks/useMyHours';
import { useWaitingPunches } from '@/hooks/useWaitingPunches';
import { useTranslation } from '@/i18n';
import { useAuthStore } from '@/store/authStore';
import { colors } from '@/styles/tokens';
import type { MyDay, MyDayStatus, MyPeriod } from '@/types/myHours';
import { formatDay, formatTime } from '@/utils/date.utils';

const PERIODS = ['week', 'current', 'previous'] as const;
const TONES: Record<MyDayStatus, ChipTone> = { approved: 'good', waiting: 'draft', working: 'plain', fix: 'bad', not_paid: 'plain' };
const dateOf = (day: string) => { const [y, m, d] = day.split('-').map(Number); return new Date(y, m - 1, d); };

export default function MyHoursScreen() {
  const { t } = useTranslation();
  const { companyId, personId } = useAuthStore();
  const { hours, savedAt, isLoading, isError, refetch, isRefetching } = useMyHours();
  const unsent = useWaitingPunches(companyId, personId).some((x) => x.status === 'pending');
  const [shown, setShown] = useState<(typeof PERIODS)[number]>('week');
  const period = hours?.[shown];
  return (
    <Page back="/(tabs)/dashboard" refreshing={isRefetching} onRefresh={refetch}>
      <Title title={t('my_hours.title')} text={period && t('my_hours.from_to', { from: formatDay(dateOf(period.start)), to: formatDay(dateOf(period.end)) })} />
      {!!savedAt && <Quiet>{t('my_hours.last_known', { when: `${formatDay(new Date(savedAt))}, ${formatTime(savedAt)}` })}</Quiet>}
      {unsent && <Quiet>{t('my_hours.unsent')}</Quiet>}
      <View style={s.periods}>
        {PERIODS.map((p) => <Button key={p} variant={shown === p ? 'primary' : 'secondary'} label={t(`my_hours.${p}`)} onPress={() => setShown(p)} />)}
      </View>
      {isLoading && <ActivityIndicator color={colors.primary} />}
      {isError && !hours && <Quiet>{t('my_hours.not_read')}</Quiet>}
      {!!period && <Totals period={period} />}
      {!!period && <Days days={period.days} />}
    </Page>
  );
}

function Totals({ period }: { period: MyPeriod }) {
  const { t } = useTranslation();
  const line = (key: 'worked' | 'approved' | 'waiting' | 'regular' | 'overtime', big = false) => {
    const name = t(`my_hours.${key}`);
    const value = numberText(period[key]);
    return (
      <View style={s.line} accessible accessibilityLabel={`${name}: ${value}`}>
        <Text style={s.name}>{name}</Text>
        <Text style={big ? s.big : s.value}>{value}</Text>
      </View>
    );
  };
  return (
    <Panel>
      {line('worked', true)}
      {line('approved')}
      {line('waiting')}
      {line('regular')}
      {line('overtime')}
    </Panel>
  );
}

function Days({ days }: { days: MyDay[] }) {
  const { t } = useTranslation();
  if (!days.length) return <Quiet>{t('my_hours.none')}</Quiet>;
  return (
    <>
      <H2>{t('my_hours.days')}</H2>
      {[...days].reverse().map((d) => {
        const detail = [
          d.breakMinutes > 0 && t('my_hours.break', { minutes: d.breakMinutes }),
          d.overtime > 0 && t('my_hours.extra', { hours: numberText(d.overtime) }),
        ].filter(Boolean).join('. ');
        return (
          <Panel key={d.day}>
            <View style={s.line}>
              <Text style={s.day}>{formatDay(dateOf(d.day))}</Text>
              <Text style={s.value}>{t('my_hours.h', { hours: numberText(d.worked) })}</Text>
            </View>
            <Chip tone={TONES[d.status]}>{t(`my_hours.status_${d.status}`)}</Chip>
            {!!d.issue && <Quiet>{t(`my_hours.issue_${d.issue.replace(/-/g, '_')}`)}</Quiet>}
            {d.status === 'working' && <Quiet>{t('my_hours.working_hint')}</Quiet>}
            {!!detail && <Quiet>{detail}</Quiet>}
          </Panel>
        );
      })}
    </>
  );
}

const s = StyleSheet.create({
  periods: { gap: 8 },
  line: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'baseline', gap: 12 },
  name: { flex: 1, fontSize: 16, color: colors.muted },
  day: { flex: 1, fontSize: 16, fontWeight: '600', color: colors.text, textTransform: 'capitalize' },
  value: { fontSize: 17, fontWeight: '600', color: colors.text },
  big: { fontSize: 28, lineHeight: 34, fontWeight: '600', color: colors.text },
});
