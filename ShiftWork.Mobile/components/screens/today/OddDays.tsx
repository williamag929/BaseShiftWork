import { useRouter } from 'expo-router';
import { H2, Row, Rows } from '@/components/kit';
import { useTranslation } from '@/i18n';
import type { DayHours } from '@/types/api';
import { formatDay } from '@/utils/date.utils';
import { requestDay } from '@/utils/hours';

/** Days that can't be approved as they are, each one opening to be corrected. */
export function OddDays({ days }: { days: DayHours[] }) {
  const { t } = useTranslation();
  const router = useRouter();
  if (!days.length) return null;
  return (
    <>
      <H2>{t('correct.odd_title')}</H2>
      <Rows>
        {[...days].sort((a, b) => a.day.localeCompare(b.day) || a.personName.localeCompare(b.personName)).map((d) => (
          <Row
            key={`${d.personId}|${d.day}`} icon="alert-circle-outline"
            title={`${d.personName}, ${formatDay(requestDay(`${d.day.slice(0, 10)}T00:00:00Z`))}`}
            text={t(`correct.issue_${d.issue ?? 'changed'}`)}
            onPress={() => router.navigate({ pathname: '/(tabs)/correct-day', params: { personId: String(d.personId), day: d.day.slice(0, 10), issue: d.issue ?? 'changed' } } as any)}
          />
        ))}
      </Rows>
    </>
  );
}
