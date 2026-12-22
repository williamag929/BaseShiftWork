import { useState } from 'react';
import { useLocalSearchParams, useRouter } from 'expo-router';
import { Button } from '@/components/ui';
import { Field, FormScreen } from '@/components/screens/account/FormScreen';
import { useTranslation } from '@/i18n';
import { accountService } from '@/services/account.service';
import { accountError } from '@/utils/accountError';
import { loginSchema } from '@/utils/schemas/auth';

export default function ForgotPasswordScreen() {
  const router = useRouter();
  const { t } = useTranslation();
  const params = useLocalSearchParams<{ email?: string }>();
  const [email, setEmail] = useState(params.email ?? '');
  const [loading, setLoading] = useState(false);
  const [sent, setSent] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const submit = async () => {
    if (loading) return;
    if (!loginSchema.shape.email.safeParse(email.trim()).success) { setError(t('auth.login.email_invalid')); return; }
    setLoading(true);
    setError(null);
    try {
      await accountService.forgotPassword(email.trim());
      setSent(true);
    } catch (e) {
      setError(accountError(t, e));
    } finally {
      setLoading(false);
    }
  };

  const back = <Button variant={sent ? 'primary' : 'ghost'} label={t('account.forgot.back')} onPress={() => (router.canGoBack() ? router.back() : router.replace('/(auth)/login' as any))} />;
  if (sent) return <FormScreen title={t('account.forgot.sent_title')} text={t('account.forgot.sent', { email: email.trim() })}>{back}</FormScreen>;
  return (
    <FormScreen title={t('account.forgot.title')} text={t('account.forgot.text')} error={error}>
      <Field label={t('auth.login.email_label')} value={email} onChangeText={setEmail} keyboardType="email-address" autoComplete="email" returnKeyType="done" onSubmitEditing={submit} />
      <Button label={t('account.forgot.submit')} onPress={submit} loading={loading} />
      {back}
    </FormScreen>
  );
}
