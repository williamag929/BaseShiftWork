import { useEffect, useState } from 'react';
import { View, StyleSheet, ActivityIndicator, Pressable } from 'react-native';
import { Text } from '@/components/ui/Text';
import { useRouter } from 'expo-router';
import type { Href } from 'expo-router';
import { StatusBar } from 'expo-status-bar';
import { useSafeAreaInsets } from 'react-native-safe-area-context';
import { colors } from '@/styles/theme';
import { hasSession } from '@/services/session';
import { Logo } from '@/components/ui/Logo';
import { useTranslation } from '@/i18n';

export default function Index() {
  const router = useRouter();
  const { t } = useTranslation();
  const insets = useSafeAreaInsets();
  const [authState, setAuthState] = useState<'checking' | 'authenticated' | 'unauthenticated'>('checking');

  useEffect(() => {
    let cancelled = false;
    (async () => {
      try {
        const signedIn = await hasSession();
        if (!cancelled) setAuthState(signedIn ? 'authenticated' : 'unauthenticated');
      } catch {
        if (!cancelled) setAuthState('unauthenticated');
      }
    })();
    return () => { cancelled = true; };
  }, []);

  if (authState === 'checking' || authState === 'authenticated') {
    return (
      <View style={[styles.container, styles.centered]}>
        <StatusBar style="dark" />
        <ActivityIndicator color={colors.primary} size="large" />
      </View>
    );
  }

  return (
    <View style={styles.container}>
      <StatusBar style="dark" />

      <View style={styles.header}>
        <Logo size={96} />
        <Text style={styles.title}>{t('index.title')}</Text>
        <Text style={styles.subtitle}>{t('index.subtitle')}</Text>
      </View>

      <View style={styles.content}>
        <Pressable
          style={({ pressed }) => [styles.button, pressed && styles.buttonPressed]}
          onPress={() => router.push('/(auth)/login' as Href)}
        >
          <Text style={styles.buttonText}>{t('index.get_started')}</Text>
        </Pressable>

        <Text style={styles.infoText}>{t('index.info')}</Text>
      </View>

      <View style={[styles.footer, { paddingBottom: 20 + insets.bottom }]}>
        <Text style={styles.footerText}>{t('index.version')}</Text>
      </View>
    </View>
  );
}

const styles = StyleSheet.create({
  container: {
    flex: 1,
    backgroundColor: colors.header,
  },
  centered: {
    justifyContent: 'center',
    alignItems: 'center',
  },
  header: {
    flex: 1,
    justifyContent: 'center',
    alignItems: 'center',
    paddingTop: 60,
  },
  title: {
    fontSize: 42,
    fontWeight: 'bold',
    color: colors.onHeader,
    marginBottom: 8,
  },
  subtitle: {
    fontSize: 18,
    color: colors.onHeaderMuted,
  },
  content: {
    flex: 2,
    justifyContent: 'center',
    alignItems: 'center',
    paddingHorizontal: 32,
  },
  button: {
    backgroundColor: colors.surface,
    paddingHorizontal: 48,
    paddingVertical: 16,
    borderRadius: 30,
    marginBottom: 24,
    elevation: 3,
    shadowColor: colors.text,
    shadowOffset: { width: 0, height: 2 },
    shadowOpacity: 0.25,
    shadowRadius: 3.84,
  },
  buttonPressed: {
    opacity: 0.8,
    transform: [{ scale: 0.97 }],
  },
  buttonText: {
    fontSize: 18,
    fontWeight: '600',
    color: colors.primary,
  },
  infoText: {
    fontSize: 14,
    color: colors.onHeaderMuted,
    textAlign: 'center',
  },
  footer: {
    padding: 20,
    alignItems: 'center',
  },
  footerText: {
    fontSize: 12,
    color: colors.onHeaderMuted,
  },
});
