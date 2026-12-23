import { View, Text, StyleSheet } from 'react-native';
import { useOutboxStatus } from '@/services/outbox';
import { refusedToShow } from '@/services/outbox.service';
import { useDeviceStore } from '@/store/deviceStore';
import { colors, spacing, radius, typography } from '@/styles/tokens';
import { useTranslation } from '@/i18n';

const MAX_LINES = 3;
const PIN_REASONS = ['wrong_pin', 'no_pin', 'missing_pin', 'too_many_attempts'];

/** Stays on the home screen so a punch the server refused does not disappear without a word. */
export function RefusedNotice({ names }: { names: Map<number, string> }) {
  const { t, locale } = useTranslation();
  const companyId = useDeviceStore((s) => s.companyId);
  const { entries } = useOutboxStatus();
  const refused = refusedToShow(entries, companyId, Date.now());

  if (refused.length === 0) return null;

  return (
    <View style={styles.card} accessibilityRole="alert">
      <Text style={styles.title}>{t('kiosk_app.refused_title', { count: refused.length })}</Text>
      {refused.slice(-MAX_LINES).reverse().map((e) => (
        <Text key={e.eventLogId} style={styles.line}>
          {names.get(e.personId) ?? ''} · {t(e.eventType === 'ClockIn' ? 'kiosk_app.refused_in' : 'kiosk_app.refused_out')} ·{' '}
          {new Date(e.eventDate).toLocaleString(locale, { weekday: 'short', day: 'numeric', hour: '2-digit', minute: '2-digit' })}
          {e.refusedReason && PIN_REASONS.includes(e.refusedReason) ? ` · ${t('kiosk_app.refused_pin')}` : ''}
        </Text>
      ))}
    </View>
  );
}

const styles = StyleSheet.create({
  card: {
    marginHorizontal: spacing.xl,
    marginTop: spacing.md,
    padding: spacing.md,
    gap: spacing.xs,
    borderRadius: radius.md,
    borderWidth: 1,
    borderColor: colors.danger,
    backgroundColor: colors.surface,
  },
  title: { ...typography.label, color: colors.danger },
  line: { ...typography.body, color: colors.text },
});
