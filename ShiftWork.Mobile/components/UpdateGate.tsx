import { type ReactNode, useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { AppState, Linking, Modal, Platform, Pressable, StyleSheet, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';
import { FullWindowOverlay } from 'react-native-screens';
import { Ionicons } from '@expo/vector-icons';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { useTranslation } from '@/i18n';
import { checkAppVersion, type VersionCheck } from '@/services/app-version';
import { outbox } from '@/services/punch-outbox';
import { colors, radius, shadow, spacing } from '@/styles/tokens';

const AGAIN_MS = 6 * 3_600_000;

/** Above everything, like the lock of the app. */
const OverEverything = ({ children }: { children: ReactNode }) => {
  if (Platform.OS === 'android') return <Modal transparent statusBarTranslucent navigationBarTranslucent onRequestClose={() => {}}>{children}</Modal>;
  return Platform.OS === 'ios' ? <FullWindowOverlay>{children}</FullWindowOverlay> : <>{children}</>;
};

/** Says when there is a newer version, and stops an app too old to work. Kept punches go on being sent meanwhile. */
export function UpdateGate() {
  const { t } = useTranslation();
  const insets = useSafeAreaInsets();
  const [check, setCheck] = useState<VersionCheck>({ state: 'ok' });
  const [closed, setClosed] = useState<string | undefined>();
  const asked = useRef(0);
  const required = useRef(false);
  const waiting = useSyncExternalStore(outbox.subscribe, outbox.getSnapshot).filter((p) => p.status === 'pending').length;

  useEffect(() => {
    const ask = async () => {
      asked.current = Date.now();
      const found = await checkAppVersion();
      required.current = found.state === 'required';
      setCheck(found);
    };
    void ask();
    const listener = AppState.addEventListener('change', (state) => {
      // While it blocks, every return asks: they may have updated, or the limit may have been taken back.
      if (state === 'active' && (required.current || Date.now() - asked.current >= AGAIN_MS)) void ask();
    });
    return () => listener.remove();
  }, []);

  const store = () => { if (check.storeUrl) Linking.openURL(check.storeUrl).catch(() => {}); };

  if (check.state === 'required') {
    return (
      <OverEverything>
        <View style={[styles.cover, { paddingTop: insets.top + spacing.xxl, paddingBottom: insets.bottom + spacing.xxl }]} accessibilityViewIsModal>
          <Ionicons name="cloud-download-outline" size={56} color={colors.primary} />
          <Text style={styles.title} accessibilityRole="header">{t('update.title')}</Text>
          <Text style={styles.text}>{t(check.storeUrl ? 'update.text' : 'update.text_no_store')}</Text>
          {waiting > 0 && <Text style={styles.waiting} accessibilityLiveRegion="polite">{t('update.waiting', { count: waiting })}</Text>}
          {!!check.storeUrl && <View style={styles.action}><Button label={t('update.button')} onPress={store} /></View>}
        </View>
      </OverEverything>
    );
  }

  if (check.state !== 'update' || closed === check.latest) return null;
  return (
    <View style={[styles.notice, { bottom: insets.bottom + 64 }]}>
      <Pressable style={styles.noticeText} onPress={store} accessibilityRole={check.storeUrl ? 'button' : 'text'}>
        <Text style={styles.noticeTitle}>{t('update.available')}</Text>
        {!!check.storeUrl && <Text style={styles.link}>{t('update.button')}</Text>}
      </Pressable>
      <Pressable style={styles.close} onPress={() => setClosed(check.latest)} accessibilityRole="button" accessibilityLabel={t('update.dismiss')}>
        <Ionicons name="close" size={20} color={colors.textSecondary} />
      </Pressable>
    </View>
  );
}

const styles = StyleSheet.create({
  cover: { ...StyleSheet.absoluteFillObject, zIndex: 100, alignItems: 'center', justifyContent: 'center', gap: spacing.lg, paddingHorizontal: spacing.xxl, backgroundColor: colors.background },
  title: { fontSize: 26, fontWeight: '700', textAlign: 'center', color: colors.text },
  text: { fontSize: 16, lineHeight: 23, textAlign: 'center', color: colors.textSecondary },
  waiting: { fontSize: 15, lineHeight: 21, textAlign: 'center', color: colors.text, backgroundColor: colors.warningLight, padding: spacing.md, borderRadius: radius.md },
  action: { alignSelf: 'stretch', marginTop: spacing.lg },
  notice: {
    position: 'absolute', left: spacing.lg, right: spacing.lg, flexDirection: 'row', alignItems: 'center',
    paddingLeft: spacing.lg, borderRadius: radius.lg, backgroundColor: colors.surface, borderWidth: 1, borderColor: colors.primary, ...shadow.elevated,
  },
  noticeText: { flex: 1, minHeight: 56, justifyContent: 'center', paddingVertical: spacing.sm },
  noticeTitle: { fontSize: 15, color: colors.text },
  link: { fontSize: 15, fontWeight: '700', color: colors.primary },
  close: { width: 48, height: 48, alignItems: 'center', justifyContent: 'center' },
});
