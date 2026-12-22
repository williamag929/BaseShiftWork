import { useState } from 'react';
import { useLocalSearchParams, useRouter } from 'expo-router';
import { Button } from '@/components/ui';
import { Field, FormScreen } from '@/components/screens/account/FormScreen';
import { useEnter } from '@/hooks/useLogin';
import { useTranslation } from '@/i18n';
import { accountService } from '@/services/account.service';
import { accountError } from '@/utils/accountError';

export default function CodeScreen() {
  const router = useRouter();
  const { t } = useTranslation();
  const enter = useEnter();
  const { ticket } = useLocalSearchParams<{ ticket: string }>();
  const [code, setCode] = useState('');
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [expired, setExpired] = useState(!ticket);

  const submit = async () => {
    if (loading || !code.trim()) return;
    setLoading(true);
    setError(null);
    try {
      await enter(await accountService.signInCode(ticket, code.trim()));
    } catch (e: any) {
      setCode('');
      setExpired(e?.code === 'ticket_expired');
      setError(accountError(t, e));
    } finally {
      setLoading(false);
    }
  };

  return (
    <FormScreen title={t('account.code.title')} text={t('account.code.text')} error={error}>
      {expired ? (
        <Button label={t('account.forgot.back')} onPress={() => router.replace('/(auth)/login' as any)} />
      ) : (
        <>
          <Field label={t('account.code.label')} hint={t('account.code.recovery')} value={code} onChangeText={setCode} autoFocus autoComplete="one-time-code" textContentType="oneTimeCode" returnKeyType="done" onSubmitEditing={submit} />
          <Button label={t('account.code.submit')} onPress={submit} loading={loading} />
        </>
      )}
    </FormScreen>
  );
}
