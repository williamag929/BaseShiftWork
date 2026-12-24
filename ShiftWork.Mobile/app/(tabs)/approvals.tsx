import { ActivityIndicator } from 'react-native';
import { useLocalSearchParams } from 'expo-router';
import { Page, Quiet, Title } from '@/components/kit';
import { ApprovedTimeOff } from '@/components/screens/today/ApprovedTimeOff';
import { OddDays } from '@/components/screens/today/OddDays';
import { DecisionCard } from '@/components/screens/today/DecisionCard';
import { useDecisions } from '@/hooks/useDecisions';
import { useTranslation } from '@/i18n';
import { colors } from '@/styles/tokens';
import { formatDay } from '@/utils/date.utils';
import { requestDay } from '@/utils/hours';

export default function ApprovalsScreen() {
  const { t } = useTranslation();
  const { kind } = useLocalSearchParams<{ kind: 'time_off' | 'hours' }>();
  const { list, busy, state, toReview, odd, working, both, ownWaiting } = useDecisions();
  const { isLoading: loading, isError: failed, refetch, isFetching } = state[kind === 'hours' ? 'hours' : 'time_off'];
  const mine = list.filter((d) => d.kind === kind);
  return (
    <Page back="/(tabs)/dashboard" refreshing={isFetching && !loading} onRefresh={refetch}>
      <Title title={t(kind === 'hours' ? 'hand.hours' : 'hand.time_off')} />
      {loading && <ActivityIndicator color={colors.primary} />}
      {!loading && !mine.length && !(kind === 'hours' && (odd.length || working.length || both.length)) && <Quiet>{t(failed ? 'decide.pull' : 'hand.nothing')}</Quiet>}
      {mine.map((d) => <DecisionCard key={d.id} decision={d} busy={busy} />)}
      {kind === 'time_off' && <ApprovedTimeOff />}
      {kind === 'hours' && ownWaiting > 0 && <Quiet>{t(ownWaiting === 1 ? 'decide.own_one' : 'decide.own', { count: ownWaiting })}</Quiet>}
      {kind === 'hours' && <OddDays days={odd} />}
      {kind === 'hours' && working.map((w) => (
        <Quiet key={`${w.personId}|${w.day}`}>{t('correct.working_row', { name: w.personName, day: formatDay(requestDay(`${w.day.slice(0, 10)}T00:00:00Z`)) })}</Quiet>
      ))}
      {kind === 'hours' && both.map((b) => (
        <Quiet key={`${b.personId}|${b.day}`}>{t('decide.two_sites', { name: b.personName, day: formatDay(requestDay(`${b.day.slice(0, 10)}T00:00:00Z`)) })}</Quiet>
      ))}
      {kind === 'hours' && !odd.length && toReview > 0 && <Quiet>{t(toReview === 1 ? 'decide.review_one' : 'decide.review', { count: toReview })}</Quiet>}
    </Page>
  );
}
