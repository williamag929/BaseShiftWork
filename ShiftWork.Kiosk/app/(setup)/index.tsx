import { useState, useCallback, useEffect } from 'react';
import {
  View,
  Text,
  Pressable,
  StyleSheet,
  ScrollView,
  ActivityIndicator,
  Image,
} from 'react-native';
import { useRouter } from 'expo-router';
import { SafeAreaView } from 'react-native-safe-area-context';
import * as Device from 'expo-device';
import * as Haptics from 'expo-haptics';
import { useDeviceStore } from '@/store/deviceStore';
import { kioskService } from '@/services/kiosk.service';
import { ActivationCodeForm } from '@/components/ActivationCodeForm';
import { colors, spacing, radius, typography, shadow } from '@/styles/tokens';
import { logger } from '@/utils/logger';
import { useTranslation } from '@/i18n';
import { Ionicons } from '@expo/vector-icons';
import { CONTROL_BORDER } from '@/services/look';
import type { KioskActivation, KioskLocation } from '@/types';

type Step = 'code' | 'location';

export default function SetupScreen() {
  const router = useRouter();
  const { t } = useTranslation();
  const enroll = useDeviceStore((s) => s.enroll);
  const { saveActivation, resetDevice, keyProblem } = useDeviceStore();

  const [step, setStep] = useState<Step>('code');
  const [activation, setActivation] = useState<Pick<KioskActivation, 'companyId' | 'deviceKey'> | null>(null);
  const [locations, setLocations] = useState<KioskLocation[]>([]);
  const [selectedLocation, setSelectedLocation] = useState<KioskLocation | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');

  const loadLocations = useCallback(async ({ companyId, deviceKey }: Pick<KioskActivation, 'companyId' | 'deviceKey'>) => {
    setError('');
    try {
      const locs = await kioskService.getLocations(companyId, deviceKey);
      setLocations(locs.filter((l) => l.isActive));
    } catch (e) {
      logger.error('[Setup] Failed to fetch locations', e);
      setError(t('kiosk_app.locations_failed'));
    }
  }, [t]);

  // The code works once, so the key is kept even if the site list fails and can be asked for again.
  const handleActivated = useCallback(async (result: Pick<KioskActivation, 'companyId' | 'deviceKey'>) => {
    await saveActivation(result);
    setActivation(result);
    setStep('location');
    await loadLocations(result);
  }, [saveActivation, loadLocations]);

  // Closed between the code and the site: go on from the saved key, the code is already used.
  useEffect(() => {
    const saved = useDeviceStore.getState();
    if (!saved.companyId || !saved.deviceKey) return;
    const resumed = { companyId: saved.companyId, deviceKey: saved.deviceKey };
    setActivation(resumed);
    setStep('location');
    void loadLocations(resumed);
  }, [loadLocations]);

  // The saved key was switched off meanwhile: only a new code helps.
  useEffect(() => {
    if (!keyProblem) return;
    setActivation(null);
    setStep('code');
    void resetDevice();
  }, [keyProblem, resetDevice]);

  const handleActivate = useCallback(async () => {
    if (!selectedLocation || !activation) {
      setError(t('kiosk_app.select_location_error'));
      return;
    }
    setLoading(true);
    try {
      const deviceName = Device.deviceName ?? 'Kiosk Device';
      const kioskDeviceId = `kiosk-${Date.now()}`;
      await enroll({
        companyId: activation.companyId,
        deviceKey: activation.deviceKey,
        locationId: selectedLocation.locationId,
        locationName: selectedLocation.name,
        kioskDeviceId: `${deviceName}-${kioskDeviceId}`,
      });
      await Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success);
      router.replace('/(kiosk)');
    } catch (e) {
      logger.error('[Setup] Enrollment failed', e);
      setError(t('kiosk_app.activate_failed'));
      await Haptics.notificationAsync(Haptics.NotificationFeedbackType.Error);
    } finally {
      setLoading(false);
    }
  }, [selectedLocation, activation, enroll, router, t]);

  return (
    <SafeAreaView style={styles.safe}>
      <ScrollView contentContainerStyle={styles.scroll} keyboardShouldPersistTaps="handled">
        <View style={styles.card}>
          <Image
            source={require('@/assets/lockup-on-dark.png')}
            style={styles.lockup}
            resizeMode="contain"
            accessibilityLabel="Loqzen"
          />
          <Text style={styles.subtitle}>
            {t(step === 'code' ? 'kiosk_app.setup_code_subtitle' : 'kiosk_app.setup_location_subtitle')}
          </Text>

          {step === 'code' && <ActivationCodeForm onActivated={handleActivated} />}

          {step === 'location' && (
            <>
              <Text style={styles.sectionLabel}>{t('kiosk_app.available_locations')}</Text>
              {locations.map((loc) => (
                <Pressable
                  key={loc.locationId}
                  style={({ pressed }) => [
                    styles.locationRow,
                    selectedLocation?.locationId === loc.locationId && styles.locationRowSelected,
                    pressed && styles.locationRowPressed,
                  ]}
                  onPress={() => setSelectedLocation(loc)}
                  accessible
                  accessibilityRole="radio"
                  accessibilityState={{ checked: selectedLocation?.locationId === loc.locationId }}
                >
                  <View style={styles.locationText}>
                    <Text style={styles.locationName}>{loc.name}</Text>
                    {loc.address && <Text style={styles.locationAddress}>{loc.address}</Text>}
                  </View>
                  {selectedLocation?.locationId === loc.locationId && (
                    <Ionicons name="checkmark-circle" size={28} color={colors.primary} />
                  )}
                </Pressable>
              ))}

              <Pressable
                style={({ pressed }) => [
                  styles.button,
                  !selectedLocation && styles.buttonDisabled,
                  pressed && styles.buttonPressed,
                ]}
                onPress={handleActivate}
                disabled={!selectedLocation || loading}
                accessibilityRole="button"
                accessibilityState={{ disabled: !selectedLocation || loading, busy: loading }}
              >
                {loading ? (
                  <ActivityIndicator color={colors.textOnPrimary} />
                ) : (
                  <Text style={styles.buttonText}>{t('kiosk_app.activate_kiosk')}</Text>
                )}
              </Pressable>

              <Pressable
                style={styles.backLink}
                accessibilityRole="button"
                onPress={() => activation && loadLocations(activation)}
              >
                <Text style={styles.backLinkText}>{t('kiosk_app.retry')}</Text>
              </Pressable>
            </>
          )}

          {error !== '' && <Text style={styles.error} accessibilityLiveRegion="polite">{error}</Text>}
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
  lockup: { width: 220, height: 64, alignSelf: 'center' },
  subtitle: { ...typography.body, color: colors.textSecondary, textAlign: 'center', marginBottom: spacing.md },
  sectionLabel: { ...typography.label, color: colors.textSecondary, marginTop: spacing.sm },
  button: { minHeight: 56, justifyContent: 'center', backgroundColor: colors.primary, borderRadius: radius.md, paddingVertical: spacing.md, alignItems: 'center', marginTop: spacing.sm },
  buttonDisabled: { backgroundColor: colors.textMuted },
  buttonPressed: { backgroundColor: colors.primaryDark },
  buttonText: { ...typography.title, color: colors.textOnPrimary },
  locationRow: { flexDirection: 'row', alignItems: 'center', gap: spacing.sm, minHeight: 56, backgroundColor: colors.surfaceElevated, borderRadius: radius.md, padding: spacing.md, borderWidth: 1.5, borderColor: CONTROL_BORDER },
  locationText: { flex: 1 },
  locationRowSelected: { borderColor: colors.primary, borderWidth: 3 },
  locationRowPressed: { opacity: 0.8 },
  locationName: { ...typography.title, color: colors.text },
  locationAddress: { ...typography.caption, color: colors.textSecondary, marginTop: 2 },
  backLink: { alignSelf: 'center', marginTop: spacing.sm, minHeight: 48, justifyContent: 'center' },
  backLinkText: { ...typography.label, color: colors.primary },
  error: { ...typography.label, color: colors.danger, textAlign: 'center', marginTop: spacing.xs },
});
