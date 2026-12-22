import { ActivityIndicator } from 'react-native';
import { useRouter } from 'expo-router';
import { H2, Page, Quiet, Row, Rows, Title } from '@/components/kit';
import { Button } from '@/components/ui';
import { usePendingSafety, useSafety } from '@/hooks/useContent';
import { useTranslation } from '@/i18n';
import type { SafetyContent } from '@/services/safety.service';
import { colors } from '@/styles/tokens';
import { labelOf } from '@/utils/labels';

export default function SafetyScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const pending = usePendingSafety();
  const all = useSafety();
  const toSign = pending.data ?? [];
  const rest = (all.data ?? []).filter((c) => !toSign.some((p) => p.safetyContentId === c.safetyContentId));
  const again = () => { pending.refetch(); all.refetch(); };
  const failed = pending.isError || all.isError;
  const row = (c: SafetyContent, signed: boolean) => (
    <Row key={c.safetyContentId} icon="shield-checkmark-outline" title={c.title} text={labelOf(t, 'safety_type', c.type)} done={signed && c.isAcknowledgedByCurrentUser} onPress={() => router.push(`/safety/${c.safetyContentId}` as any)} />
  );
  return (
    <Page back="/(tabs)/dashboard" refreshing={(pending.isFetching || all.isFetching) && !all.isLoading} onRefresh={again}>
      <Title title={t('safety.title')} />
      {(pending.isLoading || all.isLoading) && <ActivityIndicator color={colors.primary} />}
      {failed && <><Quiet>{t('safety.load_failed')}</Quiet><Button variant="secondary" label={t('common.try_again')} onPress={again} /></>}
      {toSign.length > 0 && <><H2>{t('safety.to_sign')}</H2><Rows>{toSign.map((c) => row(c, false))}</Rows></>}
      {!!pending.data && !toSign.length && <Quiet>{t('hand.talks_none')}</Quiet>}
      {rest.length > 0 && <><H2>{t('safety.others')}</H2><Rows>{rest.map((c) => row(c, true))}</Rows></>}
    </Page>
  );
}
