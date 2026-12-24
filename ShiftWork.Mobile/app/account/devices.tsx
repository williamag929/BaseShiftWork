import { useState } from 'react';
import { formatTime } from '@/utils/date.utils';
import { Pressable, StyleSheet, View } from 'react-native';
import { Text } from '@/components/ui/Text';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Ionicons } from '@expo/vector-icons';
import { Button } from '@/components/ui';
import { FormScreen } from '@/components/screens/account/FormScreen';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { accountService, type AccountDevice } from '@/services/account.service';
import { colors, radius, spacing } from '@/styles/tokens';
import { accountError } from '@/utils/accountError';

/** The API sends UTC without saying so. */
const asUtc = (value: string) => new Date(/Z|[+-]\d\d:\d\d$/.test(value) ? value : `${value}Z`);

export default function DevicesScreen() {
  const toast = useToast();
  const queryClient = useQueryClient();
  const { t, locale } = useTranslation();
  const { data = [], error } = useQuery({ queryKey: ['accountDevices'], queryFn: accountService.devices, staleTime: 0 });
  const [busy, setBusy] = useState(false);
  const others = data.filter((d) => !d.current);

  const end = async (devices: AccountDevice[]) => {
    if (busy) return;
    setBusy(true);
    try {
      for (const d of devices) await accountService.endDevice(d.sessionId);
      toast.success(t('account.devices.ended'));
    } catch (e) {
      toast.error(accountError(t, e));
    } finally {
      await queryClient.invalidateQueries({ queryKey: ['accountDevices'] });
      setBusy(false);
    }
  };

  return (
    <FormScreen header title={t('account.devices.title')} text={t('account.devices.text')} error={error ? accountError(t, error) : null}>
      {data.map((d) => {
        const name = d.device ?? t(d.client === 'web' ? 'account.devices.web' : 'account.devices.phone');
        return (
          <View key={d.sessionId} style={styles.card}>
            <Ionicons name={d.client === 'web' ? 'desktop-outline' : 'phone-portrait-outline'} size={24} color={colors.primary} />
            <View style={styles.info}>
              <Text style={styles.name}>{name}</Text>
              <Text style={styles.when}>
                {d.current ? t('account.devices.this_one') : t('account.devices.last_used', { date: `${asUtc(d.lastUsedAt).toLocaleDateString(locale, { dateStyle: 'medium' })}, ${formatTime(asUtc(d.lastUsedAt))}` })}
              </Text>
            </View>
            {!d.current && (
              <Pressable style={styles.end} onPress={() => end([d])} disabled={busy} accessibilityRole="button" accessibilityLabel={`${t('account.devices.sign_out')}, ${name}`}>
                <Text style={styles.endText}>{t('account.devices.sign_out')}</Text>
              </Pressable>
            )}
          </View>
        );
      })}
      {others.length > 1 && <Button variant="secondary" label={t('account.devices.others')} onPress={() => end(others)} loading={busy} />}
    </FormScreen>
  );
}

const styles = StyleSheet.create({
  card: { flexDirection: 'row', alignItems: 'center', gap: spacing.md, padding: spacing.lg, borderRadius: radius.lg, backgroundColor: colors.surface },
  info: { flex: 1, gap: 2 },
  name: { fontSize: 16, fontWeight: '600', color: colors.text },
  when: { fontSize: 14, color: colors.textSecondary },
  end: { minHeight: 48, justifyContent: 'center', paddingLeft: spacing.md },
  endText: { fontSize: 15, fontWeight: '600', color: colors.danger },
});
