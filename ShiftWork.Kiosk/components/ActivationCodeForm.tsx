import { useCallback, useState } from 'react';
import { ActivityIndicator, Pressable, StyleSheet, Text, TextInput } from 'react-native';
import * as Haptics from 'expo-haptics';
import { kioskService } from '@/services/kiosk.service';
import { colors, spacing, radius, typography } from '@/styles/tokens';
import { logger } from '@/utils/logger';
import { useTranslation } from '@/i18n';
import { CONTROL_BORDER, PLACEHOLDER } from '@/services/look';
import type { KioskActivation } from '@/types';

const ERRORS: Record<number, string> = {
  404: 'kiosk_app.code_invalid',
  409: 'kiosk_app.code_other_company',
  429: 'kiosk_app.code_too_many',
};

interface Props {
  /** The company this tablet already belongs to, if any. */
  companyId?: string;
  onActivated: (activation: KioskActivation) => Promise<void> | void;
}

/** The one-time code made in the web, typed on the tablet. */
export function ActivationCodeForm({ companyId, onActivated }: Props) {
  const { t } = useTranslation();
  const [code, setCode] = useState('');
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');

  const submit = useCallback(async () => {
    if (!code.trim()) {
      setError(t('kiosk_app.enter_code'));
      return;
    }
    setError('');
    setLoading(true);
    try {
      await onActivated(await kioskService.activate(code.trim(), companyId));
      await Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success);
    } catch (e) {
      logger.error('[Setup] Activation failed', e);
      const status = (e as { response?: { status?: number } })?.response?.status;
      setError(t(ERRORS[status ?? 0] ?? 'kiosk_app.code_connect_failed'));
      await Haptics.notificationAsync(Haptics.NotificationFeedbackType.Error);
    } finally {
      setLoading(false);
    }
  }, [code, companyId, onActivated, t]);

  return (
    <>
      <TextInput
        style={styles.input}
        placeholder={t('kiosk_app.code_placeholder')}
        placeholderTextColor={PLACEHOLDER}
        value={code}
        onChangeText={setCode}
        autoCapitalize="characters"
        autoCorrect={false}
        maxLength={12}
        returnKeyType="go"
        onSubmitEditing={submit}
      />
      <Pressable
        style={({ pressed }) => [styles.button, pressed && styles.buttonPressed]}
        onPress={submit}
        disabled={loading}
        accessibilityRole="button"
      >
        {loading ? (
          <ActivityIndicator color={colors.textOnPrimary} />
        ) : (
          <Text style={styles.buttonText}>{t('kiosk_app.activate_tablet')}</Text>
        )}
      </Pressable>
      {error !== '' && <Text style={styles.error} accessibilityLiveRegion="polite">{error}</Text>}
    </>
  );
}

const styles = StyleSheet.create({
  input: {
    backgroundColor: colors.surfaceElevated,
    borderWidth: 1,
    borderColor: CONTROL_BORDER,
    borderRadius: radius.md,
    paddingHorizontal: spacing.md,
    paddingVertical: spacing.md,
    minHeight: 56,
    color: colors.text,
    textAlign: 'center',
    ...typography.h2,
  },
  button: { backgroundColor: colors.primary, borderRadius: radius.md, paddingVertical: spacing.md, minHeight: 56, alignItems: 'center', justifyContent: 'center' },
  buttonPressed: { backgroundColor: colors.primaryDark },
  buttonText: { ...typography.title, color: colors.textOnPrimary },
  error: { ...typography.label, color: colors.danger, textAlign: 'center' },
});
