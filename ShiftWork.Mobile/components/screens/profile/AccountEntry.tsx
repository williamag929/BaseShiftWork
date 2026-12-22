import { useEffect, useState } from 'react';
import { Pressable, StyleSheet, Text, View } from 'react-native';
import { useRouter } from 'expo-router';
import { Ionicons } from '@expo/vector-icons';
import { useTranslation } from '@/i18n';
import { accountService } from '@/services/account.service';
import { isAccountSession } from '@/services/session';
import { useAuthStore } from '@/store/authStore';
import { colors, radius, spacing } from '@/styles/tokens';

/** Hidden with the older sign-in: its token can't use the account routes, and trying would sign the person out. */
export function AccountEntry() {
  const { t } = useTranslation();
  const router = useRouter();
  const companies = useAuthStore((s) => s.companies);
  const [show, setShow] = useState(false);
  useEffect(() => {
    (async () => {
      if (!(await isAccountSession())) return;
      setShow(true);
      // Somebody may have invited them to another company since they signed in.
      const me = await accountService.me().catch(() => null);
      if (me) useAuthStore.setState({ companies: me.companies });
    })();
  }, []);
  if (!show) return null;

  const rows = [
    { path: '/account', icon: 'person-circle-outline', label: t('account.security.entry') },
    ...(companies.length > 1 ? [{ path: '/(auth)/company-select', icon: 'business-outline', label: t('account.company.change') }] : []),
  ];
  return (
    <View style={styles.section}>
      {rows.map((row) => (
        <Pressable key={row.path} style={styles.row} onPress={() => router.push(row.path as any)} accessibilityRole="button">
          <Ionicons name={row.icon as any} size={20} color={colors.primary} />
          <Text style={styles.label}>{row.label}</Text>
          <Ionicons name="chevron-forward" size={18} color={colors.muted} />
        </Pressable>
      ))}
    </View>
  );
}

const styles = StyleSheet.create({
  section: { paddingHorizontal: spacing.lg, marginTop: spacing.lg, gap: spacing.sm },
  row: { flexDirection: 'row', alignItems: 'center', gap: spacing.md, minHeight: 52, paddingHorizontal: spacing.lg, borderRadius: radius.lg, backgroundColor: colors.surface },
  label: { flex: 1, fontSize: 16, color: colors.text },
});
