import { useState, useEffect, useRef, useCallback } from 'react';
import {
  View, Text, StyleSheet, Pressable, ActivityIndicator, Animated, ScrollView,
} from 'react-native';
import { useRouter, useLocalSearchParams } from 'expo-router';
import { SafeAreaView } from 'react-native-safe-area-context';
import * as Haptics from 'expo-haptics';
import { Ionicons } from '@expo/vector-icons';
import { useSessionStore } from '@/store/sessionStore';
import { useDeviceStore } from '@/store/deviceStore';
import { interstitialService, KioskBulletin, KioskSafety } from '@/services/interstitial.service';
import { colors, spacing, radius, typography, shadow } from '@/styles/tokens';
import { bulletinTone, safetyTypeKey, skipLeavesPending } from '@/services/look';
import { useTranslation } from '@/i18n';

type InterstitialItem =
  | { kind: 'bulletin'; data: KioskBulletin }
  | { kind: 'safety';   data: KioskSafety };

// Auto-advance after 30 s if employee walks away. Touching or scrolling starts it again.
const AUTO_ADVANCE_MS = 30_000;

export default function InterstitialScreen() {
  const router = useRouter();
  const { t } = useTranslation();
  const { personId: personIdParam } = useLocalSearchParams<{ personId: string }>();
  const personId = parseInt(personIdParam ?? '0', 10);

  const resetSession = useSessionStore((s) => s.reset);
  const { companyId, locationId } = useDeviceStore();

  const [items, setItems]     = useState<InterstitialItem[]>([]);
  const [index, setIndex]     = useState(0);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState(false);
  const [acting, setActing]   = useState(false);
  const [ackFailed, setAckFailed] = useState(false);

  const fadeAnim = useRef(new Animated.Value(1)).current;
  const autoRef  = useRef<ReturnType<typeof setTimeout> | null>(null);

  const goHome = useCallback(() => {
    if (autoRef.current) clearTimeout(autoRef.current);
    resetSession();
    router.dismissTo('/(kiosk)');
  }, [resetSession, router]);

  const scheduleAuto = useCallback(() => {
    if (autoRef.current) clearTimeout(autoRef.current);
    autoRef.current = setTimeout(goHome, AUTO_ADVANCE_MS);
  }, [goHome]);

  useEffect(() => {
    (async () => {
      try {
        const payload = await interstitialService.getPostClockout(companyId, personId, locationId || undefined);
        const built: InterstitialItem[] = [
          ...payload.urgentBulletins.map(b => ({ kind: 'bulletin' as const, data: b })),
          ...payload.pendingSafety.map(s => ({ kind: 'safety' as const, data: s })),
        ];
        setItems(built);
        if (built.length === 0) {
          goHome();
        } else {
          scheduleAuto();
        }
      } catch {
        setLoadError(true);
        autoRef.current = setTimeout(goHome, 5_000);
      } finally {
        setLoading(false);
      }
    })();

    return () => { if (autoRef.current) clearTimeout(autoRef.current); };
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const fadeTransition = (next: () => void) => {
    Animated.timing(fadeAnim, { toValue: 0, duration: 180, useNativeDriver: true }).start(() => {
      next();
      Animated.timing(fadeAnim, { toValue: 1, duration: 220, useNativeDriver: true }).start();
    });
  };

  const advance = useCallback(() => {
    const nextIndex = index + 1;
    if (nextIndex >= items.length) {
      goHome();
    } else {
      fadeTransition(() => setIndex(nextIndex));
      scheduleAuto();
    }
  }, [index, items.length, goHome, scheduleAuto]);

  const handleBulletinAck = async (b: KioskBulletin) => {
    setActing(true);
    try {
      await interstitialService.markBulletinRead(companyId, b.bulletinId, personId);
    } catch { /* non-critical — proceed anyway */ }
    await Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success);
    setActing(false);
    advance();
  };

  const handleSafetyAck = async (s: KioskSafety) => {
    setActing(true);
    try {
      await interstitialService.acknowledgeSafety(companyId, s.safetyContentId, personId);
    } catch {
      // Stays pending on the server; the skip button says so.
      if (s.isAcknowledgmentRequired) setAckFailed(true);
    }
    await Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success);
    setActing(false);
    advance();
  };

  if (loading) {
    return (
      <SafeAreaView style={styles.safe} edges={['bottom', 'left', 'right']}>
        <View style={styles.center}>
          <ActivityIndicator size="large" color={colors.primary} />
        </View>
      </SafeAreaView>
    );
  }

  if (loadError) {
    return (
      <SafeAreaView style={styles.safe} edges={['bottom', 'left', 'right']}>
        <View style={styles.center} accessibilityLiveRegion="polite">
          <Ionicons name="checkmark-circle-outline" size={72} color={colors.primary} />
          <Text style={styles.fallbackTitle}>{t('kiosk_app.no_messages')}</Text>
          <Text style={styles.fallbackBody}>{t('kiosk_app.all_set')}</Text>
          <Pressable style={[styles.primaryBtn, { backgroundColor: colors.primary, marginTop: 32 }]} onPress={goHome} accessibilityRole="button">
            <Text style={styles.primaryBtnText}>{t('kiosk_app.done')}</Text>
          </Pressable>
        </View>
      </SafeAreaView>
    );
  }

  const current = items[index];
  if (!current) return null;

  const isLast = index === items.length - 1;
  const leavesPending = skipLeavesPending(items, index, ackFailed);

  return (
    <SafeAreaView style={styles.safe} edges={['bottom', 'left', 'right']} onTouchStart={scheduleAuto}>
      {/* Progress dots */}
      <View style={styles.dotsRow}>
        {items.map((_, i) => (
          <View key={i} style={[styles.dot, i === index && styles.dotActive]} />
        ))}
      </View>

      <Animated.View style={[styles.card, { opacity: fadeAnim }]}>
        {current.kind === 'bulletin' ? (
          <BulletinSlide
            item={current.data}
            acting={acting}
            isLast={isLast}
            onAck={() => handleBulletinAck(current.data)}
            onScroll={scheduleAuto}
          />
        ) : (
          <SafetySlide
            item={current.data}
            acting={acting}
            isLast={isLast}
            onAck={() => handleSafetyAck(current.data)}
            onScroll={scheduleAuto}
          />
        )}
      </Animated.View>

      {/* Skip to home */}
      {leavesPending && <Text style={styles.skipNote}>{t('kiosk_app.skip_note')}</Text>}
      <Pressable style={styles.skipBtn} onPress={goHome} accessibilityRole="button">
        <Text style={styles.skipText}>{t(leavesPending ? 'kiosk_app.skip_unacknowledged' : 'kiosk_app.skip_all')}</Text>
      </Pressable>
    </SafeAreaView>
  );
}

/* ─── Bulletin slide ─── */
function BulletinSlide({
  item, acting, isLast, onAck, onScroll,
}: {
  item: KioskBulletin;
  acting: boolean;
  isLast: boolean;
  onAck: () => void;
  onScroll: () => void;
}) {
  const { t } = useTranslation();
  const tone = bulletinTone(item.priority);
  const accent = tone.color;

  return (
    <View style={styles.slide}>
      <View style={[styles.typeBadge, { backgroundColor: accent }]}>
        <Ionicons name="megaphone-outline" size={20} color={colors.textOnPrimary} />
        <Text style={styles.typeBadgeText}>{t('kiosk_app.bulletin_badge', { priority: t(tone.labelKey) })}</Text>
      </View>

      <ScrollView contentContainerStyle={styles.textScroll} onScroll={onScroll} scrollEventThrottle={1000}>
        <Text style={styles.slideTitle}>{item.title}</Text>
        <Text style={styles.slideBody}>{item.content}</Text>
      </ScrollView>

      <Pressable
        style={({ pressed }) => [styles.primaryBtn, { backgroundColor: colors.primary }, pressed && { opacity: 0.85 }, acting && styles.btnDisabled]}
        onPress={onAck}
        disabled={acting}
        accessibilityRole="button"
        accessibilityState={{ disabled: acting, busy: acting }}
      >
        {acting
          ? <ActivityIndicator color={colors.textOnPrimary} />
          : <Text style={styles.primaryBtnText}>{isLast ? t('kiosk_app.got_it_done') : t('kiosk_app.got_it_next')}</Text>
        }
      </Pressable>
    </View>
  );
}

/* ─── Safety slide ─── */
function SafetySlide({
  item, acting, isLast, onAck, onScroll,
}: {
  item: KioskSafety;
  acting: boolean;
  isLast: boolean;
  onAck: () => void;
  onScroll: () => void;
}) {
  const { t } = useTranslation();

  return (
    <View style={styles.slide}>
      <View style={[styles.typeBadge, { backgroundColor: colors.warning }]}>
        <Ionicons name="shield-checkmark-outline" size={20} color={colors.textOnPrimary} />
        <Text style={styles.typeBadgeText}>{t('kiosk_app.safety_badge', { type: t(safetyTypeKey(item.type)) })}</Text>
      </View>

      <ScrollView contentContainerStyle={styles.textScroll} onScroll={onScroll} scrollEventThrottle={1000}>
        <Text style={styles.slideTitle}>{item.title}</Text>
        <Text style={styles.slideBody}>{item.description}</Text>
        {!!item.textContent && (
          <View style={styles.textContentBox}>
            <Text style={styles.textContentText}>{item.textContent}</Text>
          </View>
        )}
      </ScrollView>

      {item.isAcknowledgmentRequired ? (
        <Pressable
          style={({ pressed }) => [styles.primaryBtn, { backgroundColor: colors.primary }, pressed && { opacity: 0.85 }, acting && styles.btnDisabled]}
          onPress={onAck}
          disabled={acting}
          accessibilityRole="button"
          accessibilityState={{ disabled: acting, busy: acting }}
        >
          {acting
            ? <ActivityIndicator color={colors.textOnPrimary} />
            : <>
                <Ionicons name="checkmark-done-outline" size={22} color={colors.textOnPrimary} />
                <Text style={styles.primaryBtnText}>{isLast ? t('kiosk_app.ack_done') : t('kiosk_app.ack_next')}</Text>
              </>
          }
        </Pressable>
      ) : (
        <Pressable
          style={({ pressed }) => [styles.primaryBtn, { backgroundColor: colors.primary }, pressed && { opacity: 0.85 }]}
          onPress={onAck}
          accessibilityRole="button"
        >
          <Text style={styles.primaryBtnText}>{isLast ? t('kiosk_app.noted_done') : t('kiosk_app.noted_next')}</Text>
        </Pressable>
      )}
    </View>
  );
}

const styles = StyleSheet.create({
  safe: { flex: 1, backgroundColor: colors.background },
  center: { flex: 1, alignItems: 'center', justifyContent: 'center', padding: spacing.xl },
  dotsRow:         { flexDirection: 'row', justifyContent: 'center', gap: 8, paddingVertical: spacing.md },
  dot:             { width: 8, height: 8, borderRadius: 4, backgroundColor: colors.surfaceBorder },
  dotActive:       { backgroundColor: colors.primary, width: 24 },
  card: { flex: 1, marginHorizontal: spacing.xl },
  slide:           { flex: 1, gap: spacing.md, alignItems: 'center', paddingBottom: spacing.sm },
  textScroll:      { flexGrow: 1, justifyContent: 'center', alignItems: 'center', gap: spacing.lg },
  typeBadge:       { flexDirection: 'row', alignItems: 'center', gap: 8, paddingHorizontal: 16, paddingVertical: 8, borderRadius: radius.full ?? 999, alignSelf: 'center' },
  typeBadgeText: { ...typography.label, color: colors.textOnPrimary, fontWeight: '700' },
  slideTitle:      { fontSize: 32, fontWeight: '700', color: colors.text, textAlign: 'center', letterSpacing: -0.5, lineHeight: 38 },
  slideBody: { ...typography.body, color: colors.textSecondary, textAlign: 'center', lineHeight: 30 },
  textContentBox:  { backgroundColor: colors.surface, borderRadius: radius.lg ?? 12, padding: spacing.lg, width: '100%' },
  textContentText: { ...typography.callout, color: colors.text, lineHeight: 28 },
  primaryBtn:      { flexDirection: 'row', alignItems: 'center', justifyContent: 'center', gap: 10, paddingVertical: 16, paddingHorizontal: 48, borderRadius: radius.xl ?? 16, minWidth: 280, ...shadow.raised },
  btnDisabled:     { opacity: 0.6 },
  primaryBtnText: { color: colors.textOnPrimary, fontSize: 22, fontWeight: '700', textAlign: 'center', flexShrink: 1 },
  skipNote: { ...typography.footnote, color: colors.textSecondary, textAlign: 'center', paddingHorizontal: spacing.lg },
  skipBtn: { alignSelf: 'center', minHeight: 56, minWidth: 200, alignItems: 'center', justifyContent: 'center', marginBottom: spacing.md },
  skipText: { ...typography.title, color: colors.textSecondary },
  fallbackTitle:   { fontSize: 28, fontWeight: '700', color: colors.text, marginTop: 20, textAlign: 'center' },
  fallbackBody:    { fontSize: 17, color: colors.textSecondary, marginTop: 8, textAlign: 'center' },
});
