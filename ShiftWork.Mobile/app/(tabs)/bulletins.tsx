import { useState } from 'react';
import { ActivityIndicator, StyleSheet, View } from 'react-native';
import { useRouter } from 'expo-router';
import { useQueryClient } from '@tanstack/react-query';
import { Chip, H2, Page, Panel, Quiet, Row, Rows, Title } from '@/components/kit';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { useBulletins } from '@/hooks/useContent';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { bulletinService, type Bulletin } from '@/services/bulletin.service';
import { useAuthStore } from '@/store/authStore';
import { colors } from '@/styles/tokens';
import { formatDate } from '@/utils/date.utils';

export default function BulletinsScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const toast = useToast();
  const client = useQueryClient();
  const companyId = useAuthStore((s) => s.companyId);
  const { data = [], isLoading, isError, isFetching, refetch } = useBulletins();
  const [saving, setSaving] = useState<string | null>(null);
  const unread = data.filter((b) => !b.isReadByCurrentUser);
  const read = data.filter((b) => b.isReadByCurrentUser);

  const confirm = async (b: Bulletin) => {
    setSaving(b.bulletinId);
    try {
      await bulletinService.markAsRead(companyId, b.bulletinId);
      await Promise.all([client.invalidateQueries({ queryKey: ['bulletins'] }), client.invalidateQueries({ queryKey: ['bulletins-unread'] })]);
    } catch {
      toast.error(t('bulletins.confirm_failed'));
    } finally {
      setSaving(null);
    }
  };

  return (
    <Page back="/(tabs)/dashboard" refreshing={isFetching && !isLoading} onRefresh={refetch}>
      <Title title={t('bulletins.title')} />
      {isLoading && <ActivityIndicator color={colors.primary} />}
      {isError && <><Quiet>{t('bulletins.load_failed')}</Quiet><Button variant="secondary" label={t('common.try_again')} onPress={() => refetch()} /></>}
      {!isLoading && !isError && !data.length && <Quiet>{t('bulletins.empty')}</Quiet>}
      {unread.map((b) => {
        const urgent = ['Critical', 'Urgent'].includes(b.priority) || b.type === 'Urgent';
        return (
          <Panel key={b.bulletinId}>
            <View style={s.top}><Chip tone={urgent ? 'bad' : 'draft'}>{t(urgent ? 'labels.priority.urgent' : 'bulletins.new')}</Chip><Text style={s.date}>{formatDate(b.publishedAt)}</Text></View>
            <Text style={s.title}>{b.title}</Text>
            <Text style={s.body}>{b.content}</Text>
            {!!b.attachmentUrls?.length && <Button variant="ghost" label={t('bulletins.attachments')} onPress={() => router.push(`/bulletins/${b.bulletinId}` as any)} />}
            <Button label={t('bulletins.got_it')} onPress={() => confirm(b)} loading={saving === b.bulletinId} />
          </Panel>
        );
      })}
      {read.length > 0 && (
        <>
          <H2>{t('bulletins.already')}</H2>
          <Rows>{read.map((b) => <Row key={b.bulletinId} title={b.title} text={formatDate(b.publishedAt)} onPress={() => router.push(`/bulletins/${b.bulletinId}` as any)} />)}</Rows>
        </>
      )}
    </Page>
  );
}

const s = StyleSheet.create({
  top: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center' },
  date: { fontSize: 14, color: colors.muted },
  title: { fontSize: 19, lineHeight: 25, fontFamily: 'IBMPlexSans-SemiBold', color: colors.text },
  body: { fontSize: 16, lineHeight: 23, color: colors.textSecondary },
});
