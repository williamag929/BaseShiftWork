import { View, TextInput, Pressable, StyleSheet, KeyboardAvoidingView, Platform, ScrollView, Linking } from 'react-native';
import { Text } from '@/components/ui/Text';
import { useState } from 'react';
import { Controller } from 'react-hook-form';
import { Redirect, useRouter } from 'expo-router';
import { StatusBar } from 'expo-status-bar';
import { useSafeAreaInsets } from 'react-native-safe-area-context';
import { Button } from '@/components/ui';
import { colors, spacing, radius } from '@/styles/tokens';
import { useLogin } from '@/hooks/useLogin';
import { Logo } from '@/components/ui/Logo';
import { useTranslation } from '@/i18n';
import { useAuthStore } from '@/store/authStore';

export default function LoginScreen() {
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const { t } = useTranslation();
  const { form, loading, error, handleLogin } = useLogin();
  const { control, handleSubmit, formState: { errors } } = form;
  // "Open Loqzen" on the web pages comes here, also for somebody who is already in.
  const [alreadyIn] = useState(() => !!useAuthStore.getState().personId);
  if (alreadyIn) return <Redirect href={'/(tabs)/dashboard' as any} />;

  return (
    <KeyboardAvoidingView
      style={styles.root}
      behavior={Platform.OS === 'ios' ? 'padding' : undefined}
    >
      <StatusBar style="dark" />

      <ScrollView
        contentContainerStyle={[styles.formScroll, { paddingTop: insets.top + 32, paddingBottom: insets.bottom + 28 }]}
        keyboardShouldPersistTaps="handled"
        showsVerticalScrollIndicator={false}
      >
          <View style={styles.brand}><Logo size={32} /><Text style={styles.brandName}>Loqzen</Text></View>
          <Text style={styles.title} accessibilityRole="header">{t('auth.login.enter')}</Text>

          {/* Email */}
          <View style={styles.fieldGroup}>
            <Text style={styles.label}>{t('auth.login.email_label')}</Text>
            <Controller
              control={control}
              name="email"
              render={({ field: { value, onChange } }) => (
                <View style={[styles.inputWrap, !!errors.email && styles.inputError]}>
                  <TextInput
                    style={styles.input}
                    placeholder={t('auth.login.email_placeholder')}
                    placeholderTextColor={colors.muted}
                    value={value}
                    onChangeText={onChange}
                    autoCapitalize="none"
                    keyboardType="email-address"
                    autoComplete="email"
                    returnKeyType="next"
                  />
                </View>
              )}
            />
            {errors.email && (
              <Text style={styles.errorMsg}>{t('auth.login.email_invalid')}</Text>
            )}
          </View>

          {/* Password */}
          <View style={styles.fieldGroup}>
            <Text style={styles.label}>{t('auth.login.password_label')}</Text>
            <Controller
              control={control}
              name="password"
              render={({ field: { value, onChange } }) => (
                <View style={[styles.inputWrap, !!errors.password && styles.inputError]}>
                  <TextInput
                    style={styles.input}
                    placeholder="••••••••"
                    placeholderTextColor={colors.muted}
                    value={value}
                    onChangeText={onChange}
                    secureTextEntry
                    autoComplete="password"
                    returnKeyType="done"
                    onSubmitEditing={handleSubmit(handleLogin)}
                  />
                </View>
              )}
            />
            {errors.password && (
              <Text style={styles.errorMsg}>{t('auth.login.password_required')}</Text>
            )}
          </View>

          {!!error && <Text style={styles.signInError} accessibilityRole="alert">{error}</Text>}

          <View style={styles.ctaBlock}>
            <Button
              label={loading ? t('auth.login.submitting') : t('auth.login.submit')}
              onPress={handleSubmit(handleLogin)}
              loading={loading}
            />
          </View>

          <Pressable
            style={({ pressed }) => [styles.linkRow, pressed && { opacity: 0.65 }]}
            accessibilityRole="button"
            onPress={() => router.push({ pathname: '/(auth)/forgot-password', params: { email: form.getValues('email') ?? '' } } as any)}
          >
            <Text style={[styles.linkText, styles.linkAccent]}>{t('auth.login.forgot_password')}</Text>
          </Pressable>

          <Pressable
            style={({ pressed }) => [styles.linkRow, pressed && { opacity: 0.65 }]}
            accessibilityRole="link"
            // A company signs up on the web, where its first Admin goes on working.
            onPress={() => Linking.openURL(`${(process.env.EXPO_PUBLIC_APP_URL || 'https://app.loqzen.com').replace(/\/$/, '')}/register`)}
          >
            <Text style={styles.linkText}>
              {t('auth.login.no_account')}{' '}
              <Text style={styles.linkAccent}>{t('auth.login.create_one')}</Text>
            </Text>
          </Pressable>
          <Text style={styles.invited}>{t('auth.login.invited')}</Text>
      </ScrollView>
    </KeyboardAvoidingView>
  );
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: colors.header },

  formScroll: { flexGrow: 1, paddingHorizontal: 20 },
  brand: { flexDirection: 'row', alignItems: 'center', gap: 10 },
  brandName: { fontSize: 17, fontFamily: 'Sora-SemiBold', color: colors.onHeader },
  title: { fontSize: 30, lineHeight: 37, fontWeight: '600', color: colors.onHeader, marginTop: 34, marginBottom: 24 },
  invited: { marginTop: 'auto', paddingTop: 24, fontSize: 16, lineHeight: 23, color: colors.onHeaderMuted },

  // Field
  fieldGroup: { marginBottom: 20 },
  label: {
    fontSize: 16,
    fontWeight: '500',
    color: colors.onHeader,
    marginBottom: 8,
    letterSpacing: 0.1,
  },
  inputWrap: {
    flexDirection: 'row',
    alignItems: 'center',
    backgroundColor: colors.surface,
    borderRadius: radius.lg,
    borderWidth: 1,
    borderColor: colors.inputLine,
    paddingHorizontal: 14,
    height: 52,
  },
  inputError: { borderColor: colors.danger },
  input: {
    flex: 1,
    fontSize: 16,
    color: colors.text,
    height: '100%',
  },
  errorMsg: { marginTop: 6, fontSize: 12, color: colors.danger, letterSpacing: 0.1 },

  signInError: { fontSize: 15, lineHeight: 21, fontWeight: '600', color: colors.danger, backgroundColor: colors.dangerLight, padding: 12, borderRadius: radius.md },
  ctaBlock: { marginTop: 8, marginBottom: 16 },

  // Footer link
  linkRow: { minHeight: 48, alignItems: 'center', justifyContent: 'center' },
  linkText: { fontSize: 15, color: colors.onHeaderMuted },
  linkAccent: { color: colors.primary, fontWeight: '600' },
});
