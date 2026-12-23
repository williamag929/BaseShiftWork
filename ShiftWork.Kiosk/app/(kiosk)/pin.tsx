import { useState, useCallback, useEffect, useRef } from 'react';
import {
  View,
  Text,
  Pressable,
  StyleSheet,
  ActivityIndicator,
} from 'react-native';
import { useRouter } from 'expo-router';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Image } from 'expo-image';

import * as Haptics from 'expo-haptics';
import { PinPad } from '@/components/ui/PinPad';
import { kioskService } from '@/services/kiosk.service';
import { checkPin } from '@/services/pinCheck';
import { useConfigStore } from '@/store/configStore';
import { useSessionStore } from '@/store/sessionStore';
import { useDeviceStore } from '@/store/deviceStore';
import { usePunchNavigator } from '@/hooks/usePunchNavigator';
import { colors, spacing, radius, typography, shadow } from '@/styles/tokens';
import { useTranslation } from '@/i18n';
import { logger } from '@/utils/logger';

const PIN_ERRORS = {
  wrong: 'kiosk_app.pin_incorrect',
  too_many: 'kiosk_app.pin_too_many',
  failed: 'kiosk_app.pin_failed',
  no_key: 'kiosk_app.pin_no_key',
} as const;

const KIOSK_TIMEOUT_MS = 30_000; // auto-return to home if idle for 30 s

export default function PinScreen() {
  const router = useRouter();
  const { t } = useTranslation();
  const employee = useSessionStore((s) => s.employee);
  const companyId = useDeviceStore((s) => s.companyId);
  const setSessionPin = useSessionStore((s) => s.setPin);
  const resetSession = useSessionStore((s) => s.reset);
  const goNext = usePunchNavigator();
  const [pin, setPin] = useState('');
  const [error, setError] = useState(false);
  const [errorMsg, setErrorMsg] = useState('');
  const [loading, setLoading] = useState(false);
  const timeoutRef = useRef<ReturnType<typeof setTimeout> | null>(null);

  // Idle timeout — if user taps nothing for 30 s, go back home
  const resetTimeout = useCallback(() => {
    if (timeoutRef.current) clearTimeout(timeoutRef.current);
    timeoutRef.current = setTimeout(() => {
      resetSession();
      router.dismissTo('/(kiosk)');
    }, KIOSK_TIMEOUT_MS);
  }, [router, resetSession]);

  useEffect(() => {
    resetTimeout();
    return () => {
      if (timeoutRef.current) clearTimeout(timeoutRef.current);
    };
  }, [resetTimeout]);

  // No employee in session means the user navigated here directly — bounce back
  useEffect(() => {
    if (!employee) router.dismissTo('/(kiosk)');
  }, [employee, router]);

  const handlePinChange = useCallback(
    (next: string) => {
      setError(false);
      setErrorMsg('');
      setPin(next);
      resetTimeout();
    },
    [resetTimeout]
  );

  const handleSubmit = useCallback(
    async (submittedPin: string) => {
      if (!employee || loading) return;
      setLoading(true);
      setError(false);
      setErrorMsg('');
      try {
        const locationId = useDeviceStore.getState().locationId;
        const verify = () => kioskService.verifyPin(companyId, employee.personId, submittedPin);
        const ensureKey = async () => {
          if (!useConfigStore.getState().config.pinPublicKey) {
            await useConfigStore.getState().refresh(companyId, locationId);
          }
          return !!useConfigStore.getState().config.pinPublicKey;
        };
        const result = await checkPin(verify, ensureKey);
        if (result === 'ok' || result === 'unchecked') {
          await Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success);
          setSessionPin(submittedPin, result === 'unchecked');
          await goNext('pin');
        } else {
          await Haptics.notificationAsync(Haptics.NotificationFeedbackType.Error);
          setError(true);
          setErrorMsg(t(PIN_ERRORS[result]));
          setPin('');
          resetTimeout();
        }
      } catch (err) {
        logger.error('[PIN] Could not go on', err);
        setError(true);
        setErrorMsg(t(PIN_ERRORS.failed));
        setPin('');
        resetTimeout();
      } finally {
        setLoading(false);
      }
    },
    [employee, companyId, loading, router, resetTimeout, t, setSessionPin, goNext]
  );

  if (!employee) return null;

  return (
    <SafeAreaView style={styles.safe}>
      <View style={styles.container}>
        {/* Employee info */}
        <View style={styles.profileCard}>
          <View style={styles.avatarRing}>
            {employee.photoUrl ? (
              <Image
                source={{ uri: employee.photoUrl }}
                style={styles.avatar}
                contentFit="cover"
                transition={200}
              />
            ) : (
              <View style={[styles.avatar, styles.avatarFallback]}>
                <Text style={styles.avatarInitial}>
                  {employee.name.charAt(0).toUpperCase()}
                </Text>
              </View>
            )}
          </View>
          <Text style={styles.name}>{employee.name}</Text>
          <Text style={styles.instruction}>{t('kiosk_app.enter_pin')}</Text>
        </View>

        {/* PIN pad */}
        <View style={styles.padWrapper}>
          <PinPad
            value={pin}
            maxLength={4}
            onChange={handlePinChange}
            onSubmit={handleSubmit}
            error={error}
          />

          {loading && <ActivityIndicator style={styles.loader} color={colors.primary} />}
          {errorMsg !== '' && <Text style={styles.errorMsg}>{errorMsg}</Text>}
        </View>

        <Pressable
          style={({ pressed }) => [styles.cancelBtn, pressed && { opacity: 0.6 }]}
          onPress={() => {
            resetSession();
            router.dismissTo('/(kiosk)');
          }}
        >
          <Text style={styles.cancelText}>{t('kiosk_app.cancel')}</Text>
        </Pressable>
      </View>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  safe: { flex: 1, backgroundColor: colors.background },
  container: {
    flex: 1,
    justifyContent: 'center',
    alignItems: 'center',
    gap: spacing.xxl,
    padding: spacing.xxl,
  },
  profileCard: {
    alignItems: 'center',
    gap: spacing.md,
    backgroundColor: colors.glass,
    borderRadius: radius.xl,
    borderWidth: 0.5,
    borderColor: colors.glassBorder,
    padding: spacing.xl,
    minWidth: 260,
    ...shadow.card,
  },
  avatarRing: {
    width: 108,
    height: 108,
    borderRadius: radius.full,
    borderWidth: 3,
    borderColor: colors.primary,
    justifyContent: 'center',
    alignItems: 'center',
    padding: 3,
  },
  avatar: {
    width: 96,
    height: 96,
    borderRadius: radius.full,
  },
  avatarFallback: {
    backgroundColor: colors.primary,
    justifyContent: 'center',
    alignItems: 'center',
  },
  avatarInitial: { ...typography.h1, color: colors.textOnPrimary },
  name: { ...typography.h3, color: colors.text, textAlign: 'center' },
  instruction: { ...typography.footnote, color: colors.textSecondary, letterSpacing: 0.5, textTransform: 'uppercase' },
  padWrapper: { alignItems: 'center', gap: spacing.md },
  loader: { marginTop: spacing.sm },
  errorMsg: { ...typography.caption, color: colors.danger, textAlign: 'center' },
  cancelBtn: { marginTop: spacing.md, paddingVertical: spacing.sm, paddingHorizontal: spacing.xl },
  cancelText: { ...typography.label, color: colors.textMuted },
});
