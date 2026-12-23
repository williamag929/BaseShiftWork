import { useEffect, useState } from 'react';
import { StyleSheet, View } from 'react-native';
import { useRouter } from 'expo-router';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { Field, FormScreen } from '@/components/screens/account/FormScreen';
import { useTranslation } from '@/i18n';
import { accountService } from '@/services/account.service';
import { colors, radius, spacing } from '@/styles/tokens';
import { accountError } from '@/utils/accountError';
import { loginSchema } from '@/utils/schemas/auth';

const RESEND_SECONDS = 60;
const isEmail = (text: string) => loginSchema.shape.email.safeParse(text.trim()).success;

/**
 * A company starts from the phone. The password is chosen from the email, so nobody can use somebody else's address,
 * and nothing is sent until the button is pressed, under what it will do.
 */
export default function CreateCompanyScreen() {
  const router = useRouter();
  const { t, locale } = useTranslation();
  const [name, setName] = useState('');
  const [email, setEmail] = useState('');
  const [company, setCompany] = useState('');
  const [companyEmail, setCompanyEmail] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [sent, setSent] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [wait, setWait] = useState(0);

  useEffect(() => {
    if (!wait) return;
    const timer = setTimeout(() => setWait(wait - 1), 1000);
    return () => clearTimeout(timer);
  }, [wait]);

  const run = async (action: () => Promise<unknown>) => {
    if (loading) return;
    setLoading(true);
    setError(null);
    try { await action(); } catch (e) { setError(accountError(t, e)); } finally { setLoading(false); }
  };

  const create = () => {
    const missing = !name.trim() ? 'name_needed' : !isEmail(email) ? 'email_needed' : !company.trim() ? 'company_needed'
      : companyEmail !== null && !isEmail(companyEmail) ? 'company_email_needed' : null;
    if (missing) { setError(t(`create_company.${missing}`)); return; }
    void run(async () => {
      await accountService.signUp({
        email: email.trim(), displayName: name.trim(), companyName: company.trim(), companyEmail: (companyEmail ?? email).trim(),
        timeZone: Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC', language: locale.slice(0, 2), ownerIsEmployee: true,
      });
      setSent(true);
      setWait(RESEND_SECONDS);
    });
  };
  const resend = () => run(async () => { await accountService.resendVerification(email.trim()); setWait(RESEND_SECONDS); });
  const toSignIn = () => (router.canGoBack() ? router.back() : router.replace('/(auth)/login' as any));

  if (sent) {
    return (
      <FormScreen title={t('create_company.sent_title')} text={t('create_company.sent', { email: email.trim() })} error={error}>
        <Button label={t('create_company.confirmed')} onPress={toSignIn} />
        <Button variant="secondary" label={wait ? t('create_company.resend_wait', { seconds: wait }) : t('create_company.resend')} onPress={resend} disabled={wait > 0} loading={loading} />
        <Button variant="ghost" label={t('create_company.correct')} onPress={() => { setSent(false); setError(null); }} />
      </FormScreen>
    );
  }

  const time = new Date().toLocaleTimeString(locale, { hour: 'numeric', minute: '2-digit' });
  const steps = [
    t('create_company.step_link', { email: email.trim() || t('create_company.your_email') }),
    t('create_company.step_company', { company: company.trim() || t('create_company.your_company') }),
    t('create_company.step_time', { time }),
    t('create_company.step_safe'),
  ];

  return (
    <FormScreen title={t('create_company.title')} error={error}>
      <Field label={t('create_company.name')} value={name} onChangeText={setName} autoCapitalize="words" autoComplete="name" />
      <Field label={t('create_company.email')} value={email} onChangeText={setEmail} keyboardType="email-address" autoComplete="email" />
      <Field label={t('create_company.company')} value={company} onChangeText={setCompany} autoCapitalize="words" />
      {companyEmail === null
        ? <Button variant="ghost" label={t('create_company.other_email')} onPress={() => setCompanyEmail('')} />
        : <Field label={t('create_company.company_email')} value={companyEmail} onChangeText={setCompanyEmail} keyboardType="email-address" />}
      <View style={s.plan}>
        <Text style={s.heading}>{t('create_company.what_happens')}</Text>
        {steps.map((step, i) => <Text key={i} style={s.step}>{`${i + 1}. ${step}`}</Text>)}
      </View>
      <Button label={t('create_company.send')} onPress={create} loading={loading} />
      <Button variant="ghost" label={t('create_company.back')} onPress={toSignIn} />
    </FormScreen>
  );
}

const s = StyleSheet.create({
  plan: { gap: spacing.sm, padding: spacing.lg, borderRadius: radius.lg, borderWidth: 1, borderColor: colors.borderOpaque, backgroundColor: colors.surface },
  heading: { fontSize: 16, fontWeight: '600', color: colors.text },
  step: { fontSize: 15, lineHeight: 21, color: colors.textSecondary },
});
