import {
  View, Text, TextInput, Pressable, StyleSheet,
  KeyboardAvoidingView, Platform, ScrollView, Linking,
} from 'react-native';
import { useState } from 'react';
import { Controller } from 'react-hook-form';
import { Redirect, useRouter } from 'expo-router';
import { StatusBar } from 'expo-status-bar';
import { Ionicons } from '@expo/vector-icons';
import { useSafeAreaInsets } from 'react-native-safe-area-context';
import Animated, { FadeInDown, FadeInUp } from 'react-native-reanimated';
import { Button } from '@/components/ui';
import { colors, spacing, radius } from '@/styles/tokens';
import { useLogin } from '@/hooks/useLogin';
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
      <StatusBar style="light" />

      {/* Hero banner */}
      <Animated.View entering={FadeInDown.duration(500)} style={[styles.hero, { paddingTop: insets.top + 32 }]}>
        <View style={styles.logoMark}>
          <Ionicons name="time" size={36} color="#fff" />
        </View>
        <Text style={styles.heroTitle}>Loqzen</Text>
        <Text style={styles.heroSub}>{t('auth.login.subtitle')}</Text>
      </Animated.View>

      {/* Form sheet */}
      <Animated.View entering={FadeInUp.delay(120).duration(500)} style={styles.sheet}>
        <ScrollView
          contentContainerStyle={[styles.formScroll, { paddingBottom: insets.bottom + 32 }]}
          keyboardShouldPersistTaps="handled"
          showsVerticalScrollIndicator={false}
        >
          {/* Email */}
          <View style={styles.fieldGroup}>
            <Text style={styles.label}>{t('auth.login.email_label')}</Text>
            <Controller
              control={control}
              name="email"
              render={({ field: { value, onChange } }) => (
                <View style={[styles.inputWrap, !!errors.email && styles.inputError]}>
                  <Ionicons name="mail-outline" size={18} color={colors.muted} style={styles.inputIcon} />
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
                  <Ionicons name="lock-closed-outline" size={18} color={colors.muted} style={styles.inputIcon} />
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
        </ScrollView>
      </Animated.View>
    </KeyboardAvoidingView>
  );
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: colors.primary },

  // Hero
  hero: {
    alignItems: 'center',
    paddingBottom: 36,
    paddingHorizontal: spacing.xxxl,
  },
  logoMark: {
    width: 72,
    height: 72,
    borderRadius: 22,
    backgroundColor: 'rgba(255,255,255,0.18)',
    alignItems: 'center',
    justifyContent: 'center',
    marginBottom: 16,
    borderWidth: 1.5,
    borderColor: 'rgba(255,255,255,0.3)',
  },
  heroTitle: {
    fontSize: 32,
    fontWeight: '700',
    color: '#fff',
    letterSpacing: -0.5,
    marginBottom: 6,
  },
  heroSub: { fontSize: 16, color: 'rgba(255,255,255,0.82)', letterSpacing: -0.2 },

  // Form sheet (floats on top of hero)
  sheet: {
    flex: 1,
    backgroundColor: colors.background,
    borderTopLeftRadius: 28,
    borderTopRightRadius: 28,
    overflow: 'hidden',
  },
  formScroll: { paddingHorizontal: 28, paddingTop: 32 },

  // Field
  fieldGroup: { marginBottom: 20 },
  label: {
    fontSize: 13,
    fontWeight: '600',
    color: colors.textSecondary,
    marginBottom: 8,
    letterSpacing: 0.1,
  },
  inputWrap: {
    flexDirection: 'row',
    alignItems: 'center',
    backgroundColor: colors.surface,
    borderRadius: radius.lg,
    borderWidth: 1,
    borderColor: colors.border,
    paddingHorizontal: 14,
    height: 52,
  },
  inputError: { borderColor: colors.danger },
  inputIcon: { marginRight: 10 },
  input: {
    flex: 1,
    fontSize: 16,
    color: colors.text,
    height: '100%',
  },
  errorMsg: { marginTop: 6, fontSize: 12, color: colors.danger, letterSpacing: 0.1 },

  signInError: { fontSize: 15, lineHeight: 21, fontWeight: '600', color: '#B3261E', backgroundColor: colors.dangerLight, padding: 12, borderRadius: radius.md },
  ctaBlock: { marginTop: 8, marginBottom: 16 },

  // Footer link
  linkRow: { minHeight: 48, alignItems: 'center', justifyContent: 'center' },
  linkText: { fontSize: 15, color: colors.muted },
  linkAccent: { color: colors.primary, fontWeight: '600' },
});
