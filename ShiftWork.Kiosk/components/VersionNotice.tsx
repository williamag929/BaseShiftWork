import { Linking, Pressable, StyleSheet, Text, View } from 'react-native';
import { useQuery } from '@tanstack/react-query';
import { Ionicons } from '@expo/vector-icons';
import { useTranslation } from '@/i18n';
import { checkAppVersion } from '@/services/app-version';
import { colors, radius, spacing, typography } from '@/styles/tokens';

const AGAIN_MS = 6 * 3_600_000;

/**
 * A tablet never stops people from punching, however old its app is: the idle screen only asks them to tell the
 * manager, and the manager's area says what to do.
 */
export function VersionNotice({ place }: { place: 'idle' | 'admin' }) {
  const { t } = useTranslation();
  const { data } = useQuery({ queryKey: ['app-version'], queryFn: checkAppVersion, staleTime: AGAIN_MS, refetchInterval: AGAIN_MS });
  if (!data || data.state === 'ok') return null;

  if (place === 'idle') return <Text style={styles.line}>{t('kiosk_app.update_tell_manager')}</Text>;

  const url = data.storeUrl;
  return (
    <View style={[styles.card, data.state === 'required' && styles.required]}>
      <Ionicons name="cloud-download-outline" size={28} color={colors.primary} />
      <Text style={styles.message}>{t(data.state === 'required' ? 'kiosk_app.update_required' : 'kiosk_app.update_available')}</Text>
      {!!url && (
        <Pressable style={styles.button} onPress={() => void Linking.openURL(url).catch(() => {})} accessibilityRole="button">
          <Text style={styles.buttonText}>{t('kiosk_app.update_button')}</Text>
        </Pressable>
      )}
    </View>
  );
}

const styles = StyleSheet.create({
  line: { ...typography.caption, color: colors.textSecondary, textAlign: 'center', paddingVertical: spacing.xs, paddingHorizontal: spacing.xl },
  card: { flexDirection: 'row', flexWrap: 'wrap', alignItems: 'center', gap: spacing.md, padding: spacing.lg, borderRadius: radius.lg, backgroundColor: colors.surface, borderWidth: 1, borderColor: colors.primary },
  required: { borderColor: colors.danger, borderWidth: 2 },
  message: { ...typography.body, color: colors.text, flex: 1, minWidth: 200 },
  button: { minHeight: 56, paddingHorizontal: spacing.lg, alignItems: 'center', justifyContent: 'center', borderRadius: radius.md, backgroundColor: colors.primary },
  buttonText: { ...typography.label, color: colors.textOnPrimary },
});
