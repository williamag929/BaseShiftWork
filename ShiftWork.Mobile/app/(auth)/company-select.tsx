import { useEffect, useState } from 'react';
import {
  View,
  Text,
  FlatList,
  Pressable,
  ActivityIndicator,
  StyleSheet,
} from 'react-native';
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
        <StatusBar style="light" />
        <ActivityIndicator size="large" color={colors.primary} />
        <Text style={styles.loadingText}>{t('auth.company_select.loading')}</Text>
      </View>
    );
  }

  if (companies.length === 0) {
    return (
      <View style={styles.centered}>
        <StatusBar style="light" />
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
      <StatusBar style="light" />

      <View style={styles.header}>
        <Text style={styles.greeting}>{t('auth.company_select.welcome')}</Text>
        <Text style={styles.subtitle}>{t('auth.company_select.select')}</Text>
      </View>

      <FlatList
        data={companies}
        keyExtractor={(item) => item.companyId}
        contentContainerStyle={styles.list}
        ListFooterComponent={leave}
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
              <View style={styles.avatar}>
                <Text style={styles.avatarText}>
                  {(item.name || '?')[0].toUpperCase()}
                </Text>
              </View>
              <View style={styles.cardBody}>
                <Text style={styles.companyName}>{item.name}</Text>
                {!item.personId && <Text style={styles.companyEmail}>{t('account.company.no_record')}</Text>}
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
    backgroundColor: colors.background,
  },
  centered: {
    flex: 1,
    backgroundColor: colors.background,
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
    backgroundColor: colors.primary,
    paddingTop: 64,
    paddingBottom: spacing.xl,
    paddingHorizontal: spacing.xl,
  },
  greeting: {
    fontSize: 28,
    fontWeight: '700',
    color: '#fff',
    marginBottom: 4,
  },
  subtitle: {
    fontSize: 16,
    color: 'rgba(255,255,255,0.8)',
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
    shadowColor: '#000',
    shadowOffset: { width: 0, height: 2 },
    shadowOpacity: 0.08,
    shadowRadius: 8,
    elevation: 3,
  },
  cardPressed: {
    opacity: 0.85,
    transform: [{ scale: 0.98 }],
  },
  cardSelecting: {
    opacity: 0.6,
  },
  avatar: {
    width: 48,
    height: 48,
    borderRadius: 24,
    backgroundColor: colors.primary,
    justifyContent: 'center',
    alignItems: 'center',
    marginRight: spacing.md,
  },
  avatarText: {
    fontSize: 20,
    fontWeight: '700',
    color: '#fff',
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
