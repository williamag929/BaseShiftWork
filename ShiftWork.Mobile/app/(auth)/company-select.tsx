import { useEffect, useState } from 'react';
import { View, FlatList, Pressable, ActivityIndicator, StyleSheet } from 'react-native';
import { Text } from '@/components/ui/Text';
import { useRouter } from 'expo-router';
import { StatusBar } from 'expo-status-bar';
import * as Haptics from 'expo-haptics';
import Animated, { FadeInDown } from 'react-native-reanimated';
import { useAuthStore } from '@/store/authStore';
import { Button } from '@/components/ui';
import { accountService, type MyCompany } from '@/services/account.service';
import { useToast } from '@/hooks/useToast';
import { logger } from '@/utils/logger';
import { colors, spacing, radius } from '@/styles/tokens';
import { Logo } from '@/components/ui/Logo';
import { useTranslation } from '@/i18n';

export default function CompanySelectScreen() {
  const router = useRouter();
  const toast = useToast();
  const { t } = useTranslation();
  const stored = useAuthStore((s) => s.companies);
  const signOut = useAuthStore((s) => s.signOut);
  const [companies, setCompanies] = useState<MyCompany[]>(stored);
  const [loading, setLoading] = useState(stored.length === 0);
  const [selecting, setSelecting] = useState<string | null>(null);

  // Asked again: somebody may have invited them, or taken them off a company, since they signed in.
  useEffect(() => {
    accountService.me()
      .then((me) => setCompanies(me.companies))
      .catch((err) => logger.warn('[CompanySelect] failed to refresh companies:', err))
      .finally(() => setLoading(false));
  }, []);

  const selectCompany = async (company: MyCompany) => {
    setSelecting(company.companyId);
    try {
      await useAuthStore.getState().selectCompany(company);
      Haptics.selectionAsync();
      router.replace('/(tabs)/dashboard' as any);
    } catch (err) {
      logger.error('[CompanySelect] failed to select company:', err);
      toast.error(t('account.error.unknown'));
      setSelecting(null);
    }
  };

  const leave = <Button variant="ghost" label={t('profile.sign_out')} onPress={async () => { await signOut(); router.replace('/(auth)/login' as any); }} />;

  if (loading) {
    return (
      <View style={styles.centered}>
        <StatusBar style="dark" />
        <ActivityIndicator size="large" color={colors.primary} />
        <Text style={styles.loadingText}>{t('auth.company_select.loading')}</Text>
      </View>
    );
  }

  if (companies.length === 0) {
    return (
      <View style={styles.centered}>
        <StatusBar style="dark" />
        <Text style={styles.emptyTitle}>{t('auth.company_select.no_companies')}</Text>
        <Text style={styles.emptySubtitle}>
          {t('account.company.none')}
        </Text>
        {leave}
      </View>
    );
  }

  return (
    <View style={styles.container}>
      <StatusBar style="dark" />

      <View style={styles.header}>
        <View style={styles.brand}><Logo size={32} /><Text style={styles.brandName}>Loqzen</Text></View>
        <Text style={styles.greeting} accessibilityRole="header">{t('auth.company_select.where')}</Text>
      </View>

      <FlatList
        data={companies}
        keyExtractor={(item) => item.companyId}
        contentContainerStyle={styles.list}
        ListFooterComponent={<>{companies.length > 1 && <Text style={styles.each}>{t('auth.company_select.each')}</Text>}{leave}</>}
        renderItem={({ item, index }) => (
          <Animated.View entering={FadeInDown.delay(index * 80).springify()}>
            <Pressable
              style={({ pressed }) => [
                styles.card,
                pressed && styles.cardPressed,
                selecting === item.companyId && styles.cardSelecting,
              ]}
              onPress={() => selectCompany(item)}
              disabled={selecting !== null || !item.personId}
            >
              <View style={styles.cardBody}>
                <Text style={styles.companyName}>{item.name}</Text>
                <Text style={styles.companyEmail}>{item.personId ? item.roles.join(', ') || t('auth.company_select.employee') : t('account.company.no_record')}</Text>
              </View>
              {selecting === item.companyId ? (
                <ActivityIndicator size="small" color={colors.primary} />
              ) : (
                <Text style={styles.chevron}>›</Text>
              )}
            </Pressable>
          </Animated.View>
        )}
      />
    </View>
  );
}

const styles = StyleSheet.create({
  container: {
    flex: 1,
    backgroundColor: colors.header,
  },
  centered: {
    flex: 1,
    backgroundColor: colors.header,
    justifyContent: 'center',
    alignItems: 'center',
    padding: spacing.xl,
  },
  loadingText: {
    marginTop: spacing.md,
    fontSize: 14,
    color: colors.muted,
  },
  emptyTitle: {
    fontSize: 20,
    fontWeight: '700',
    color: colors.text,
    marginBottom: spacing.sm,
    textAlign: 'center',
  },
  emptySubtitle: {
    fontSize: 14,
    color: colors.muted,
    textAlign: 'center',
    lineHeight: 22,
  },
  header: {
    backgroundColor: colors.header,
    paddingTop: 64,
    paddingBottom: spacing.xl,
    paddingHorizontal: spacing.xl,
  },
  brand: { flexDirection: 'row', alignItems: 'center', gap: 10 },
  brandName: { fontSize: 17, fontFamily: 'Sora-SemiBold', color: colors.onHeader },
  each: { fontSize: 16, lineHeight: 23, color: colors.onHeaderMuted },
  greeting: {
    fontSize: 30,
    lineHeight: 37,
    marginTop: 34,
    fontWeight: '600',
    color: colors.onHeader,
    marginBottom: 4,
  },
  list: {
    padding: spacing.lg,
    gap: spacing.md,
  },
  card: {
    backgroundColor: colors.surface,
    borderRadius: radius.lg,
    padding: spacing.lg,
    flexDirection: 'row',
    alignItems: 'center',
    borderWidth: 1,
    borderColor: colors.headerLine,
  },
  cardPressed: {
    opacity: 0.85,
    transform: [{ scale: 0.98 }],
  },
  cardSelecting: {
    opacity: 0.6,
  },
  cardBody: {
    flex: 1,
  },
  companyName: {
    fontSize: 16,
    fontWeight: '600',
    color: colors.text,
    marginBottom: 2,
  },
  companyEmail: {
    fontSize: 13,
    color: colors.muted,
  },
  chevron: {
    fontSize: 24,
    color: colors.muted,
    marginLeft: spacing.sm,
  },
});
