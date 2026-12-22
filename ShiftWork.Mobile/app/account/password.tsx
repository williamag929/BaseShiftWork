import { useState } from 'react';
import { useRouter } from 'expo-router';
import { Button } from '@/components/ui';
import { Field, FormScreen } from '@/components/screens/account/FormScreen';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { accountService } from '@/services/account.service';
import { accountError, passwordProblem } from '@/utils/accountError';

export default function ChangePasswordScreen() {
  const router = useRouter();
  const toast = useToast();
  const { t } = useTranslation();
  const [current, setCurrent] = useState('');
  const [password, setPassword] = useState('');
  const [repeated, setRepeated] = useState('');
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const submit = async () => {
    if (loading) return;
    const problem = passwordProblem(t, password, repeated);
    setError(problem);
    if (problem) return;
    setLoading(true);
    try {
      await accountService.changePassword(current, password);
      toast.success(t('account.password.done'));
      router.back();
    } catch (e) {
      setError(accountError(t, e));
    } finally {
      setLoading(false);
    }
  };

  return (
    <FormScreen header title={t('account.password.title')} error={error}>
      <Field label={t('account.password.current')} value={current} onChangeText={setCurrent} secureTextEntry autoComplete="current-password" />
      <Field label={t('account.password.new')} hint={t('account.password.hint')} value={password} onChangeText={setPassword} secureTextEntry autoComplete="new-password" />
      <Field label={t('account.password.repeat')} value={repeated} onChangeText={setRepeated} secureTextEntry autoComplete="new-password" returnKeyType="done" onSubmitEditing={submit} />
      <Button label={t('account.password.submit')} onPress={submit} loading={loading} />
    </FormScreen>
  );
}
