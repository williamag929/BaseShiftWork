import { useCallback } from 'react';
import { Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';
import { Redirect, useRouter } from 'expo-router';
import { SafeAreaView } from 'react-native-safe-area-context';
import { ActivationCodeForm } from '@/components/ActivationCodeForm';
import { useDeviceStore } from '@/store/deviceStore';
import { colors, spacing, radius, typography, shadow } from '@/styles/tokens';
import { useTranslation } from '@/i18n';
import type { KioskActivation } from '@/types';

/** Gives an installed tablet its key: the first time, or again after it was switched off. */
export default function ActivateScreen() {
  const router = useRouter();
  const { t } = useTranslation();
  const isEnrolled = useDeviceStore((s) => s.isEnrolled);
  const companyId = useDeviceStore((s) => s.companyId);
  const keyProblem = useDeviceStore((s) => s.keyProblem);
  const activate = useDeviceStore((s) => s.activate);
  const resetDevice = useDeviceStore((s) => s.resetDevice);

  const handleActivated = useCallback(
    async ({ deviceKey }: KioskActivation) => {
      await activate(deviceKey);
      router.replace('/(kiosk)');
    },
    [activate, router]
  );

  if (!isEnrolled) return <Redirect href="/(setup)" />;

  const subtitle =
    keyProblem === 'refused'
      ? 'kiosk_app.tablet_switched_off'
      : keyProblem === 'required'
        ? 'kiosk_app.tablet_activation_required'
        : 'kiosk_app.activate_subtitle';

  return (
    <SafeAreaView style={styles.safe}>
      <ScrollView contentContainerStyle={styles.scroll} keyboardShouldPersistTaps="handled">
        <View style={styles.card}>
          <Text style={styles.title}>Loqzen</Text>
          <Text style={styles.subtitle}>{t(subtitle)}</Text>
          <ActivationCodeForm companyId={companyId} onActivated={handleActivated} />
          {/* A tablet the server turns away can't go back to the clock screen; it can only start over. */}
          <Pressable
            style={styles.link}
            accessibilityRole="button"
            onPress={async () => {
              if (!keyProblem) {
                router.replace('/(kiosk)');
                return;
              }
              await resetDevice();
              router.replace('/(setup)');
            }}
          >
            <Text style={styles.linkText}>{t(keyProblem ? 'kiosk_app.start_over' : 'kiosk_app.back')}</Text>
          </Pressable>
        </View>
      </ScrollView>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  safe: { flex: 1, backgroundColor: colors.background },
  scroll: { flexGrow: 1, justifyContent: 'center', alignItems: 'center', padding: spacing.xxl },
  card: {
    width: '100%',
    maxWidth: 480,
    backgroundColor: colors.surface,
    borderRadius: radius.xl,
    padding: spacing.xxl,
    gap: spacing.md,
    ...shadow.raised,
  },
  title: { ...typography.h1, color: colors.primary, textAlign: 'center' },
  subtitle: { ...typography.body, color: colors.textSecondary, textAlign: 'center' },
  link: { alignSelf: 'center', minHeight: 48, justifyContent: 'center', paddingHorizontal: spacing.md },
  linkText: { ...typography.label, color: colors.primary },
});
