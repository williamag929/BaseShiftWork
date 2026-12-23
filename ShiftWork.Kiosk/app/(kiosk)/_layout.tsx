import { Redirect, Stack, useRouter } from 'expo-router';
import { View, Text, Pressable, StyleSheet, Image, useWindowDimensions } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { useState, useEffect } from 'react';
import { useDeviceStore } from '@/store/deviceStore';
import { useSessionStore } from '@/store/sessionStore';
import { kioskService } from '@/services/kiosk.service';
import { colors, spacing, typography, zIndex } from '@/styles/tokens';
import { CONTROL_BORDER, MAX_FONT_SCALE } from '@/services/look';
import { Ionicons } from '@expo/vector-icons';
import * as Haptics from 'expo-haptics';
import { useTranslation } from '@/i18n';

function LanguageToggle() {
  const { locale, setLocale } = useTranslation();

  return (
    <View style={styles.langToggle}>
      {(['en', 'es'] as const).map((code) => (
        <Pressable
          key={code}
          style={[styles.langBtn, locale === code && styles.langBtnActive]}
          onPress={() => {
            Haptics.selectionAsync();
            setLocale(code);
          }}
          accessible
          accessibilityRole="button"
          accessibilityState={{ selected: locale === code }}
        >
          <Text style={[styles.langText, locale === code && styles.langTextActive]} maxFontSizeMultiplier={MAX_FONT_SCALE}>
            {code.toUpperCase()}
          </Text>
        </Pressable>
      ))}
    </View>
  );
}

function KioskHeader() {
  const router = useRouter();
  const { t, locale } = useTranslation();
  const locationName = useDeviceStore((s) => s.locationName);
  const [time, setTime] = useState(new Date());
  // A narrow tablet has no room for the site name between the clock and the buttons.
  const narrow = useWindowDimensions().width < 700;

  useEffect(() => {
    const t = setInterval(() => setTime(new Date()), 1000);
    return () => clearInterval(t);
  }, []);

  const formattedTime = time.toLocaleTimeString(locale, {
    hour: '2-digit',
    minute: '2-digit',
  });
  const formattedDate = time.toLocaleDateString(locale, {
    weekday: 'long',
    month: 'long',
    day: 'numeric',
  });

  const site = (
    <Text style={[styles.location, narrow && styles.locationNarrow]} numberOfLines={2} maxFontSizeMultiplier={MAX_FONT_SCALE}>
      {locationName}
    </Text>
  );

  return (
    <View style={[styles.header, narrow && styles.headerNarrow]}>
      <View style={styles.headerLeft}>
        <Image source={require('@/assets/mark-on-dark.png')} style={styles.mark} />
        <View style={styles.when}>
          <Text style={styles.clock} numberOfLines={1} maxFontSizeMultiplier={MAX_FONT_SCALE}>{formattedTime}</Text>
          <Text style={styles.date} numberOfLines={1} maxFontSizeMultiplier={MAX_FONT_SCALE}>{formattedDate}</Text>
        </View>
      </View>

      {!narrow && site}

      <View style={styles.headerRight}>
        <LanguageToggle />
        <Pressable
          style={({ pressed }) => [styles.adminBtn, pressed && styles.adminBtnPressed]}
          onPress={async () => {
            await Haptics.impactAsync(Haptics.ImpactFeedbackStyle.Light);
            router.push('/(admin)');
          }}
          accessible
          accessibilityRole="button"
          accessibilityLabel={t('kiosk_app.admin_aria')}
        >
          <Ionicons name="settings-outline" size={28} color={colors.textSecondary} />
        </Pressable>
      </View>
      {narrow && site}
    </View>
  );
}

export default function KioskLayout() {
  const resetSession = useSessionStore((s) => s.reset);
  const companyId = useDeviceStore((s) => s.companyId);
  const { t, applyServerLocale } = useTranslation();
  const router = useRouter();
  const needsActivation = useDeviceStore((s) => s.isEnrolled && !s.deviceKey);
  const keyProblem = useDeviceStore((s) => s.keyProblem);

  // Reset the per-transaction session whenever we navigate back to this scope
  useEffect(() => {
    resetSession();
  }, [resetSession]);

  // Seed the locale from CompanySettings.DefaultLanguage when no one has
  // toggled the language on this device yet
  useEffect(() => {
    if (!companyId) return;
    kioskService
      .getDefaultLanguage(companyId)
      .then(applyServerLocale)
      .catch(() => {});
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [companyId]);

  if (keyProblem) return <Redirect href="/(setup)/activate" />;

  return (
    <View style={styles.root}>
      {/* Android draws behind the status bar. */}
      <SafeAreaView edges={['top', 'left', 'right']}>
        <KioskHeader />
      </SafeAreaView>
      {needsActivation && (
        <Pressable
          style={styles.notActivated}
          onPress={() => router.push('/(setup)/activate')}
          accessibilityRole="button"
        >
          <Text style={styles.notActivatedText}>{t('kiosk_app.not_activated')}</Text>
        </Pressable>
      )}
      <View style={styles.content}>
        <Stack
          screenOptions={{
            headerShown: false, contentStyle: { backgroundColor: colors.background },
            animation: 'slide_from_right',
          }}
        />
      </View>
    </View>
  );
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: colors.background },
  header: { flexDirection: 'row', alignItems: 'center', gap: spacing.md, paddingHorizontal: spacing.lg, paddingVertical: spacing.sm, backgroundColor: colors.background, zIndex: zIndex.header, borderBottomWidth: 1, borderBottomColor: colors.separator },
  mark: { width: 36, height: 36 },
  headerNarrow: { flexWrap: 'wrap', justifyContent: 'space-between' },
  locationNarrow: { flex: 0, flexBasis: '100%' },
  headerLeft: { flexDirection: 'row', alignItems: 'center', gap: spacing.md, flexShrink: 1, minWidth: 0, maxWidth: 260 },
  when: { flexShrink: 1 },
  clock: { fontSize: 30, lineHeight: 36, fontWeight: '700' as const, color: colors.text },
  date: { ...typography.caption, lineHeight: 20, color: colors.textSecondary },
  location: { flex: 1, ...typography.label, color: colors.textSecondary, textAlign: 'center' },
  headerRight: { flexDirection: 'row', alignItems: 'center', gap: spacing.sm },
  langToggle: { flexDirection: 'row', borderRadius: 8, borderWidth: 1, borderColor: CONTROL_BORDER, overflow: 'hidden' },
  langBtn: { minWidth: 52, minHeight: 48, alignItems: 'center', justifyContent: 'center' },
  langBtnActive: { backgroundColor: colors.primary },
  langText: { ...typography.label, color: colors.textSecondary },
  langTextActive: { color: colors.textOnPrimary },
  adminBtn: { minWidth: 48, minHeight: 48, alignItems: 'center', justifyContent: 'center' },
  adminBtnPressed: { opacity: 0.4 },
  content: { flex: 1 },
  notActivated: {
    minHeight: 48,
    alignItems: 'center',
    justifyContent: 'center',
    paddingHorizontal: spacing.xl,
    backgroundColor: colors.primaryLight,
  },
  notActivatedText: { ...typography.label, color: colors.text, textAlign: 'center' },
});
