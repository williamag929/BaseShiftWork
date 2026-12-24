import { View, TextInput, StyleSheet, ActivityIndicator } from 'react-native';
import { Text } from '@/components/ui/Text';
import { Controller } from 'react-hook-form';
import { Ionicons } from '@expo/vector-icons';
import * as Haptics from 'expo-haptics';
import { SectionHeader } from '@/components/ui';
import { PressableScale } from '@/components/ui/PressableScale';
import { colors, spacing, radius } from '@/styles/tokens';
import { useTranslation } from '@/i18n';
import type { UseProfileReturn } from '@/hooks/useProfile';

interface Props {
  profile: Pick<UseProfileReturn, 'person' | 'editMode' | 'setEditMode' | 'saving' | 'form' | 'saveProfile' | 'cancelEdit'>;
}

export function ProfileInfoSection({ profile }: Props) {
  const { t } = useTranslation();
  const { editMode, setEditMode, saving, form, saveProfile, cancelEdit } = profile;
  const { control, handleSubmit, formState: { errors } } = form;

  return (
    <View style={styles.section}>
      <SectionHeader
        title={t('profile.personal')}
        rightSlot={!editMode ? (
          <PressableScale
            onPress={() => { setEditMode(true); Haptics.impactAsync(Haptics.ImpactFeedbackStyle.Light); }}
            style={styles.editBtn}
          >
            <Ionicons name="pencil-outline" size={16} color={colors.primary} />
            <Text style={styles.editBtnText}>{t('common.edit')}</Text>
          </PressableScale>
        ) : null}
      />
      <View style={styles.card}>
        {!!profile.person?.employeeNumber && (
          <View style={styles.fieldGroup} accessible accessibilityLabel={`${t('profile.employee_number')}: ${profile.person.employeeNumber}`}>
            <Text style={styles.label}>{t('profile.employee_number')}</Text>
            <Text style={[styles.input, styles.inputDisabled]}>{profile.person.employeeNumber}</Text>
          </View>
        )}
        <View style={styles.fieldGroup}>
          <Text style={styles.label}>{t('common.name')}</Text>
          {profile.person?.canEditName ? (
            <Controller
              control={control}
              name="name"
              render={({ field: { value, onChange } }) => (
                <TextInput style={[styles.input, !editMode && styles.inputDisabled]} value={value} onChangeText={onChange} placeholder={t('auth.register.full_name')} editable={editMode} maxLength={100} />
              )}
            />
          ) : (
            <>
              <Text style={[styles.input, styles.inputDisabled]}>{profile.person?.name}</Text>
              <Text style={styles.hint}>{t('profile.name_locked')}</Text>
            </>
          )}
          {errors.name && <Text style={styles.error}>{t(errors.name.message ?? '')}</Text>}
        </View>

        <View style={styles.fieldGroup}>
          <Text style={styles.label}>{t('auth.register.email')}</Text>
          <Text style={[styles.input, styles.inputDisabled]}>{profile.person?.email}</Text>
          <Text style={styles.hint}>{t('profile.email_account')}</Text>
        </View>

        <View style={styles.fieldGroup}>
          <Text style={styles.label}>{t('profile.phone')}</Text>
          <Controller
            control={control}
            name="phoneNumber"
            render={({ field: { value, onChange } }) => (
              <TextInput style={[styles.input, !editMode && styles.inputDisabled]} value={value} onChangeText={onChange} placeholder={t('profile.phone')} keyboardType="phone-pad" editable={editMode} maxLength={30} />
            )}
          />
        </View>

        {editMode && (
          <View style={styles.btnRow}>
            <PressableScale onPress={cancelEdit} style={[styles.btn, styles.btnSecondary]} disabled={saving}>
              <Text style={styles.btnSecondaryText}>{t('common.cancel')}</Text>
            </PressableScale>
            <PressableScale
              onPress={() => { Haptics.impactAsync(Haptics.ImpactFeedbackStyle.Medium); handleSubmit(saveProfile)(); }}
              style={[styles.btn, styles.btnPrimary]}
              disabled={saving}
            >
              {saving ? <ActivityIndicator color={colors.onPrimary} size="small" /> : <Text style={styles.btnPrimaryText}>{t('profile.save')}</Text>}
            </PressableScale>
          </View>
        )}
      </View>
    </View>
  );
}

const styles = StyleSheet.create({
  section: { paddingHorizontal: spacing.lg, paddingTop: 16, paddingBottom: 4 },
  card: {
    backgroundColor: colors.surface, borderRadius: radius.xl, padding: 16,
    shadowColor: colors.text, shadowOffset: { width: 0, height: 1 }, shadowOpacity: 0.05, shadowRadius: 3, elevation: 1,
  },
  fieldGroup: { marginBottom: 16 },
  label: { fontSize: 12, fontWeight: '600', color: colors.muted, textTransform: 'uppercase', letterSpacing: 0.4, marginBottom: 6 },
  input: {
    backgroundColor: colors.background, borderWidth: 1, borderColor: colors.border,
    borderRadius: radius.lg, paddingHorizontal: 14, paddingVertical: 11,
    fontSize: 15, color: colors.text,
  },
  inputDisabled: { color: colors.muted, backgroundColor: colors.background },
  hint: { marginTop: 4, fontSize: 13, lineHeight: 18, color: colors.muted },
  error: { marginTop: 4, fontSize: 12, color: colors.danger },
  editBtn: { flexDirection: 'row', alignItems: 'center', gap: 4 },
  editBtnText: { color: colors.primary, fontSize: 14, fontWeight: '600' },
  btnRow: { flexDirection: 'row', gap: 12, marginTop: 12 },
  btn: { flex: 1, paddingVertical: 13, borderRadius: radius.lg, alignItems: 'center' },
  btnPrimary: { backgroundColor: colors.primary },
  btnPrimaryText: { color: colors.onPrimary, fontSize: 15, fontWeight: '600' },
  btnSecondary: { backgroundColor: colors.borderOpaque + '40', borderWidth: 1, borderColor: colors.border },
  btnSecondaryText: { color: colors.text, fontSize: 15, fontWeight: '600' },
});
