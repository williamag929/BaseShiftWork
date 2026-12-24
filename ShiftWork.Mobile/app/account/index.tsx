import { useState } from 'react';
import { Pressable, StyleSheet, View } from 'react-native';
import { Text } from '@/components/ui/Text';
import { useRouter } from 'expo-router';
import { useQuery } from '@tanstack/react-query';
import { Ionicons } from '@expo/vector-icons';
import { Button } from '@/components/ui';
import { FormScreen } from '@/components/screens/account/FormScreen';
import { useTranslation } from '@/i18n';
import { accountService } from '@/services/account.service';
import { colors, radius, spacing } from '@/styles/tokens';
import { accountError } from '@/utils/accountError';

export default function AccountScreen() {
  const router = useRouter();
  const { t } = useTranslation();
  const { data: me, error } = useQuery({ queryKey: ['me'], queryFn: accountService.me, staleTime: 0 });
  const [notice, setNotice] = useState<string | null>(null);

  const resend = async () => {
    try {
      await accountService.resendVerification(me!.email);
      setNotice(t('account.security.resent', { email: me!.email }));
    } catch (e) {
      setNotice(accountError(t, e));
    }
  };

  const rows = [
    { path: '/account/password', icon: 'key-outline', label: t('account.security.password'), value: '' },
    { path: '/account/second-step', icon: 'shield-checkmark-outline', label: t('account.security.second_step'), value: me ? t(me.secondStepOn ? 'account.security.second_step_on' : 'account.security.second_step_off') : '' },
    { path: '/account/devices', icon: 'phone-portrait-outline', label: t('account.security.devices'), value: '' },
  ] as const;

  return (
    <FormScreen header title={t('account.security.title')} text={me?.email} error={error ? accountError(t, error) : null}>
      {me && !me.emailVerified && (
        <View style={styles.notice}>
          <Text style={styles.noticeText}>{notice ?? t('account.security.unverified')}</Text>
          {!notice && <Button variant="secondary" label={t('account.security.resend')} onPress={resend} />}
        </View>
      )}
      <View style={styles.card}>
        {rows.map((row, i) => (
          <Pressable key={row.path} style={[styles.row, i > 0 && styles.line]} onPress={() => router.push(row.path as any)} accessibilityRole="button">
            <Ionicons name={row.icon} size={22} color={colors.primary} />
            <Text style={styles.label}>{row.label}</Text>
            <Text style={styles.value}>{row.value}</Text>
            <Ionicons name="chevron-forward" size={18} color={colors.muted} />
          </Pressable>
        ))}
      </View>
      {/* Last and apart: it is the one thing here that can't be undone. */}
      <View style={styles.card}>
        <Pressable style={styles.row} onPress={() => router.push('/account/delete' as any)} accessibilityRole="button">
          <Ionicons name="trash-outline" size={22} color={colors.danger} />
          <Text style={[styles.label, styles.danger]}>{t('account.delete.entry')}</Text>
          <Ionicons name="chevron-forward" size={18} color={colors.muted} />
        </Pressable>
      </View>
    </FormScreen>
  );
}

const styles = StyleSheet.create({
  notice: { gap: spacing.md, padding: spacing.lg, borderRadius: radius.lg, backgroundColor: colors.warningLight },
  noticeText: { fontSize: 15, lineHeight: 21, color: colors.text },
  card: { borderRadius: radius.lg, backgroundColor: colors.surface, paddingHorizontal: spacing.lg },
  row: { flexDirection: 'row', alignItems: 'center', gap: spacing.md, minHeight: 56 },
  line: { borderTopWidth: StyleSheet.hairlineWidth, borderTopColor: colors.borderOpaque },
  label: { flex: 1, fontSize: 16, color: colors.text },
  value: { fontSize: 15, color: colors.textSecondary },
  danger: { color: colors.danger, fontWeight: '600' },
});
