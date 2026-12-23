import { ActivityIndicator } from 'react-native';
import { useLocalSearchParams } from 'expo-router';
import { Page, Quiet, Title } from '@/components/kit';
import { OddDays } from '@/components/screens/today/OddDays';
import { DecisionCard } from '@/components/screens/today/DecisionCard';
import { useDecisions } from '@/hooks/useDecisions';
import { useTranslation } from '@/i18n';
import { colors } from '@/styles/tokens';

export default function ApprovalsScreen() {
  const { t } = useTranslation();
  const { kind } = useLocalSearchParams<{ kind: 'time_off' | 'hours' }>();
  const { list, busy, state, toReview, odd } = useDecisions();
  const { isLoading: loading, isError: failed, refetch, isFetching } = state[kind === 'hours' ? 'hours' : 'time_off'];
  const mine = list.filter((d) => d.kind === kind);
  return (
    <Page back="/(tabs)/dashboard" refreshing={isFetching && !loading} onRefresh={refetch}>
      <Title title={t(kind === 'hours' ? 'hand.hours' : 'hand.time_off')} />
      {loading && <ActivityIndicator color={colors.primary} />}
      {!loading && !mine.length && !(kind === 'hours' && odd.length) && <Quiet>{t(failed ? 'decide.pull' : 'hand.nothing')}</Quiet>}
      {mine.map((d) => <DecisionCard key={d.id} decision={d} busy={busy} />)}
      {kind === 'hours' && <OddDays days={odd} />}
      {kind === 'hours' && !odd.length && toReview > 0 && <Quiet>{t(toReview === 1 ? 'decide.review_one' : 'decide.review', { count: toReview })}</Quiet>}
    </Page>
  );
}
