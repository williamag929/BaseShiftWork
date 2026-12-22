import { type ReactNode, useCallback, useEffect, useRef, useState } from 'react';
import { AppState, Modal, Platform, StyleSheet, View } from 'react-native';
import { Text } from '@/components/ui/Text';
import { usePathname, useRouter } from 'expo-router';
import { FullWindowOverlay } from 'react-native-screens';
import { Ionicons } from '@expo/vector-icons';
import { Button } from '@/components/ui';
import { useTranslation } from '@/i18n';
import { biometricAuthService } from '@/services/biometricAuth.service';
import { useAuthStore } from '@/store/authStore';
import { colors, spacing } from '@/styles/tokens';

export const AWAY_MS = 5 * 60_000;

/** Above photos, shift details and anything else already open, which a plain view would leave in sight. */
const OverEverything = ({ children }: { children: ReactNode }) =>
  Platform.OS === 'android' ? <Modal transparent statusBarTranslucent navigationBarTranslucent onRequestClose={() => {}}>{children}</Modal> : <FullWindowOverlay>{children}</FullWindowOverlay>;

/** Covers the app until its owner unlocks it. Tapping a tag is a punch, not a visit, so it doesn't ask. */
export function AppLock() {
  const { t } = useTranslation();
  const router = useRouter();
  const pathname = usePathname();
  const personId = useAuthStore((s) => s.personId);
  const signOut = useAuthStore((s) => s.signOut);
  const [locked, setLocked] = useState(false);
  // Finding out whether the lock is on takes a moment, and what is behind can't be in sight meanwhile.
  const [checking, setChecking] = useState(false);
  const [startChecked, setStartChecked] = useState(false);
  const leftAt = useRef<number | null>(null);
  const asking = useRef(false);
  const covered = !!personId && !pathname.startsWith('/t/');
  const show = locked && covered;

  const lockIfOn = useCallback(async () => {
    setChecking(true);
    if (await biometricAuthService.isEnabled().catch(() => true)) setLocked(true);
    setChecking(false);
  }, []);

  // Restored from the last time, which is not the same as having just typed the password.
  const restored = useAuthStore((s) => s.restored);
  useEffect(() => {
    if (restored && !startChecked) lockIfOn().then(() => setStartChecked(true));
  }, [restored, startChecked, lockIfOn]);

  useEffect(() => {
    const listener = AppState.addEventListener('change', (state) => {
      if (state === 'background') leftAt.current = Date.now();
      else if (state === 'active' && leftAt.current !== null) {
        if (Date.now() - leftAt.current >= AWAY_MS) lockIfOn();
        leftAt.current = null;
      }
    });
    return () => listener.remove();
  }, [lockIfOn]);

  const unlock = useCallback(async () => {
    if (asking.current) return;
    asking.current = true;
    try { if (await biometricAuthService.authenticate(t('account.lock.prompt'))) setLocked(false); } catch { /* stays locked */ } finally { asking.current = false; }
  }, [t]);

  // Asks by itself once each time it shows.
  const unlockRef = useRef(unlock);
  unlockRef.current = unlock;
  useEffect(() => { if (show) unlockRef.current(); }, [show]);

  if ((checking || (restored && !startChecked)) && !locked && covered) return <View style={styles.cover} testID="lock-cover" />;
  if (!show) return null;
  return (
    <OverEverything>
      <View style={styles.cover} accessibilityViewIsModal>
        <Ionicons name="lock-closed" size={44} color={colors.primary} />
        <Text style={styles.title} accessibilityRole="header">{t('account.lock.title')}</Text>
        <Button label={t('account.lock.unlock')} onPress={unlock} />
        <Button variant="ghost" label={t('account.lock.use_password')} onPress={async () => { await signOut(); setLocked(false); router.replace('/(auth)/login' as any); }} />
      </View>
    </OverEverything>
  );
}

const styles = StyleSheet.create({
  cover: { ...StyleSheet.absoluteFillObject, zIndex: 100, elevation: 100, alignItems: 'center', justifyContent: 'center', gap: spacing.lg, padding: spacing.xxxl, backgroundColor: colors.background },
  title: { fontSize: 22, fontWeight: '700', color: colors.text, marginBottom: spacing.md },
});
