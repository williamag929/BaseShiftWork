import { useState, useCallback, useEffect, useRef } from 'react';
import {
  View,
  Text,
  TextInput,
  Pressable,
  StyleSheet,
  ScrollView,
  ActivityIndicator,
} from 'react-native';
import { useRouter } from 'expo-router';
import { SafeAreaView } from 'react-native-safe-area-context';

import * as Haptics from 'expo-haptics';
import { Ionicons } from '@expo/vector-icons';
import { useQuery } from '@tanstack/react-query';
import { kioskService } from '@/services/kiosk.service';
import { useDeviceStore } from '@/store/deviceStore';
import { colors, spacing, radius, typography, shadow } from '@/styles/tokens';
import { useTranslation } from '@/i18n';
import { CONTROL_BORDER, PLACEHOLDER } from '@/services/look';
import { OutboxStatusCard } from '@/components/OutboxStatusCard';
import { VersionNotice } from '@/components/VersionNotice';
import { outbox } from '@/services/outbox';
import { startOver } from '@/services/startOver';
import { openAdmin, tabletRefusal } from '@/services/adminAccess';
import { watchAdminIdle } from '@/services/adminLock';
import type { KioskLocation } from '@/types';

const ACCESS_ERRORS = {
  wrong: 'kiosk_app.incorrect_password',
  not_set: 'kiosk_app.admin_no_password',
  too_many: 'kiosk_app.admin_too_many',
  not_activated: 'kiosk_app.admin_needs_activation',
  key_refused: 'kiosk_app.admin_key_refused',
  no_connection: 'kiosk_app.admin_no_connection',
  failed: 'kiosk_app.admin_failed',
} as const;

type AdminStep = 'password' | 'menu' | 'changeLocation';

export default function AdminScreen() {
  const router = useRouter();
  const { t } = useTranslation();
  const { companyId, locationName, kioskDeviceId, enroll, resetDevice } = useDeviceStore();

  const [step, setStep] = useState<AdminStep>('password');
  const [password, setPassword] = useState('');
  const [verifying, setVerifying] = useState(false);
  const [authError, setAuthError] = useState('');
  const [selectedLocation, setSelectedLocation] = useState<KioskLocation | null>(null);
  const [saving, setSaving] = useState(false);
  const [saveFailed, setSaveFailed] = useState(false);
  const unlocked = useRef(false);
  const idle = useRef<ReturnType<typeof watchAdminIdle> | null>(null);
  const open = step !== 'password';

  useEffect(() => {
    unlocked.current = open;
    if (!open) return undefined;
    idle.current = watchAdminIdle(() => {
      // Also read by a confirmation that was left on screen.
      unlocked.current = false;
      setStep('password');
      setPassword('');
      setSelectedLocation(null);
      setSaveFailed(false);
    });
    return () => idle.current?.stop();
  }, [open]);

  const { data: locations = [], isLoading: locationsLoading, isError: locationsFailed, error: locationsError, refetch } = useQuery({
    queryKey: ['kiosk-locations', companyId],
    queryFn: () => kioskService.getLocations(companyId),
    enabled: step === 'changeLocation',
  });

  const activeLocations = locations.filter((loc) => loc.isActive);
  const refusal = tabletRefusal(locationsError);
  const locationsProblem = locationsFailed
    ? t(refusal ? ACCESS_ERRORS[refusal] : 'kiosk_app.locations_failed')
    : activeLocations.length === 0
      ? t('kiosk_app.no_locations')
      : null;

  const handleVerifyPassword = useCallback(async () => {
    if (!password.trim()) return;
    setVerifying(true);
    setAuthError('');
    try {
      const access = await openAdmin(() => kioskService.openAdmin(companyId, password));
      if (access === 'ok') {
        await Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success);
        setStep('menu');
      } else {
        setAuthError(t(ACCESS_ERRORS[access]));
        setPassword('');
        await Haptics.notificationAsync(Haptics.NotificationFeedbackType.Error);
      }
    } finally {
      setVerifying(false);
    }
  }, [password, companyId, t]);

  const handleChangeLocation = useCallback(async () => {
    if (!selectedLocation) return;
    setSaving(true);
    setSaveFailed(false);
    try {
      await enroll({
        companyId,
        locationId: selectedLocation.locationId,
        locationName: selectedLocation.name,
        kioskDeviceId,
      });
      await Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success);
      router.replace('/(kiosk)');
    } catch {
      setSaveFailed(true);
      await Haptics.notificationAsync(Haptics.NotificationFeedbackType.Error);
    } finally {
      setSaving(false);
    }
  }, [selectedLocation, companyId, enroll, router]);

  const handleResetDevice = useCallback(async () => {
    await startOver(outbox, async () => {
      await resetDevice();
      router.replace('/(setup)');
    }, t, { always: true, allowed: () => unlocked.current });
  }, [resetDevice, router, t]);

  return (
    <SafeAreaView style={styles.safe} onTouchStart={() => idle.current?.touched()}>
      <View style={styles.header}>
        <Pressable onPress={() => router.back()} style={styles.closeBtn} accessibilityRole="button" accessibilityLabel={t('kiosk_app.back_plain')}>
          <Ionicons name="close" size={28} color={colors.text} />
        </Pressable>
        <Text style={styles.title}>{t('kiosk_app.admin_settings')}</Text>
      </View>

      <ScrollView
        contentContainerStyle={styles.content}
        keyboardShouldPersistTaps="handled"
        onScroll={() => idle.current?.touched()}
        scrollEventThrottle={1000}
      >

        {/* ── Step 1: Password gate ── */}
        {step === 'password' && (
          <View style={styles.card}>
            <Ionicons name="lock-closed-outline" size={48} color={colors.primary} />
            <Text style={styles.cardTitle}>{t('kiosk_app.enter_admin_password')}</Text>
            <TextInput
              style={styles.input}
              placeholder={t('kiosk_app.admin_password_ph')}
              placeholderTextColor={PLACEHOLDER}
              value={password}
              onChangeText={setPassword}
              secureTextEntry
              autoFocus
              onSubmitEditing={handleVerifyPassword}
              returnKeyType="done"
            />
            {authError !== '' && <Text style={styles.error} accessibilityLiveRegion="polite">{authError}</Text>}
            <Pressable
              style={({ pressed }) => [styles.primaryBtn, pressed && { opacity: 0.85 }]}
              onPress={handleVerifyPassword}
              disabled={verifying}
              accessibilityRole="button"
            >
              {verifying ? (
                <ActivityIndicator color={colors.textOnPrimary} />
              ) : (
                <Text style={styles.primaryBtnText}>{t('kiosk_app.verify')}</Text>
              )}
            </Pressable>
          </View>
        )}

        {/* ── Step 2: Admin menu ── */}
        {step === 'menu' && (
          <View style={styles.menuContainer}>
            <Text style={styles.cardTitle}>{t('kiosk_app.admin_menu_title')}</Text>
            <Text style={styles.subtitle}>{t('kiosk_app.current_location', { location: locationName })}</Text>
            <VersionNotice place="admin" />
            <OutboxStatusCard />

            <Pressable
              style={({ pressed }) => [styles.menuCard, pressed && { opacity: 0.85 }]}
              onPress={() => setStep('changeLocation')}
              accessibilityRole="button"
            >
              <Ionicons name="location-outline" size={32} color={colors.primary} />
              <View style={styles.menuCardText}>
                <Text style={styles.menuCardTitle}>{t('kiosk_app.change_location')}</Text>
                <Text style={styles.menuCardSub}>{t('kiosk_app.change_location_sub')}</Text>
              </View>
              <Ionicons name="chevron-forward" size={20} color={colors.textMuted} />
            </Pressable>

            <Pressable
              style={({ pressed }) => [styles.menuCard, styles.dangerCard, pressed && { opacity: 0.85 }]}
              onPress={handleResetDevice}
              accessibilityRole="button"
            >
              <Ionicons name="trash-outline" size={32} color={colors.danger} />
              <View style={styles.menuCardText}>
                <Text style={[styles.menuCardTitle, { color: colors.danger }]}>{t('kiosk_app.reset_device')}</Text>
                <Text style={styles.menuCardSub}>{t('kiosk_app.reset_device_sub')}</Text>
              </View>
              <Ionicons name="chevron-forward" size={20} color={colors.textMuted} />
            </Pressable>
          </View>
        )}

        {/* ── Step 3: Change Location ── */}
        {step === 'changeLocation' && (
          <View style={styles.menuContainer}>
            <Pressable style={styles.backLink} onPress={() => setStep('menu')} accessibilityRole="button">
              <Ionicons name="arrow-back" size={18} color={colors.primary} />
              <Text style={styles.backText}>{t('kiosk_app.back_plain')}</Text>
            </Pressable>
            <Text style={styles.cardTitle}>{t('kiosk_app.select_location')}</Text>

            {locationsLoading ? (
              <ActivityIndicator color={colors.primary} size="large" style={{ marginTop: spacing.xl }} />
            ) : locationsProblem ? (
              <>
                <Text style={styles.error} accessibilityLiveRegion="polite">{locationsProblem}</Text>
                <Pressable style={styles.primaryBtn} onPress={() => void refetch()} accessibilityRole="button">
                  <Text style={styles.primaryBtnText}>{t('kiosk_app.retry')}</Text>
                </Pressable>
              </>
            ) : (
              <>
                {activeLocations.map((loc) => (
                  <Pressable
                    key={loc.locationId}
                    style={({ pressed }) => [
                      styles.locationRow,
                      selectedLocation?.locationId === loc.locationId && styles.locationRowSelected,
                      pressed && { opacity: 0.8 },
                    ]}
                    onPress={() => setSelectedLocation(loc)}
                    accessibilityRole="radio"
                    accessibilityState={{ checked: selectedLocation?.locationId === loc.locationId }}
                  >
                    <Text
                      style={[
                        styles.locationText,
                        selectedLocation?.locationId === loc.locationId && styles.locationTextSelected,
                      ]}
                    >
                      {loc.name}
                    </Text>
                    {selectedLocation?.locationId === loc.locationId && (
                      <Ionicons name="checkmark-circle" size={20} color={colors.primary} />
                    )}
                  </Pressable>
                ))}

                {saveFailed && <Text style={styles.error} accessibilityLiveRegion="polite">{t('kiosk_app.site_save_failed')}</Text>}

                <Pressable
                  style={({ pressed }) => [
                    styles.primaryBtn,
                    { marginTop: spacing.lg },
                    (!selectedLocation || saving) && { opacity: 0.5 },
                    pressed && { opacity: 0.85 },
                  ]}
                  onPress={handleChangeLocation}
                  disabled={!selectedLocation || saving}
                  accessibilityRole="button"
                >
                  {saving ? (
                    <ActivityIndicator color={colors.textOnPrimary} />
                  ) : (
                    <Text style={styles.primaryBtnText}>{t('kiosk_app.save_location')}</Text>
                  )}
                </Pressable>
              </>
            )}
          </View>
        )}
      </ScrollView>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  safe: { flex: 1, backgroundColor: colors.background },
  header: {
    flexDirection: 'row',
    alignItems: 'center',
    paddingHorizontal: spacing.xl,
    paddingTop: spacing.xl,
    paddingBottom: spacing.md,
    gap: spacing.md,
  },
  closeBtn: { minWidth: 48, minHeight: 48, alignItems: 'center', justifyContent: 'center' },
  title: { ...typography.h2, color: colors.text },
  content: {
    padding: spacing.xxl,
    gap: spacing.xl,
    maxWidth: 600,
    alignSelf: 'center',
    width: '100%',
  },
  card: {
    backgroundColor: colors.surface,
    borderRadius: radius.lg,
    padding: spacing.xxl,
    alignItems: 'center',
    gap: spacing.lg,
    ...shadow.card,
  },
  cardTitle: { ...typography.h2, color: colors.text },
  subtitle: { ...typography.body, color: colors.textSecondary },
  input: {
    width: '100%',
    backgroundColor: colors.surfaceElevated,
    borderRadius: radius.md,
    borderWidth: 1,
    borderColor: CONTROL_BORDER,
    padding: spacing.md,
    color: colors.text,
    ...typography.body,
  },
  error: { ...typography.label, color: colors.danger, textAlign: 'center' },
  primaryBtn: { width: '100%', minHeight: 56, justifyContent: 'center', backgroundColor: colors.primary, borderRadius: radius.md, paddingVertical: spacing.md, alignItems: 'center' },
  primaryBtnText: { ...typography.title, color: colors.textOnPrimary },
  menuContainer: { gap: spacing.md },
  menuCard: {
    flexDirection: 'row',
    alignItems: 'center',
    backgroundColor: colors.surface,
    borderRadius: radius.lg,
    padding: spacing.xl,
    gap: spacing.md,
    ...shadow.card,
  },
  dangerCard: { borderWidth: 1, borderColor: colors.danger + '44' },
  menuCardText: { flex: 1 },
  menuCardTitle: { ...typography.title, color: colors.text },
  menuCardSub: { ...typography.caption, color: colors.textSecondary },
  backLink: { minHeight: 48, flexDirection: 'row', alignItems: 'center', gap: spacing.xs, marginBottom: spacing.sm },
  backText: { ...typography.label, color: colors.primary },
  locationRow: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    backgroundColor: colors.surface,
    borderRadius: radius.md,
    minHeight: 48,
    padding: spacing.md,
    borderWidth: 1.5,
    borderColor: CONTROL_BORDER,
  },
  locationRowSelected: { borderColor: colors.primary, backgroundColor: colors.primary + '1A' },
  locationText: { ...typography.body, color: colors.textSecondary },
  locationTextSelected: { color: colors.primary },
});
