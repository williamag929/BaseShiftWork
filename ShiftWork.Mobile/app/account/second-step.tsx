import { useEffect, useState } from 'react';
import { BackHandler, Linking, Share, StyleSheet, View } from 'react-native';
import { Text } from '@/components/ui/Text';
import { Stack, useLocalSearchParams, useRouter } from 'expo-router';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { usePreventScreenCapture } from 'expo-screen-capture';
import { Button } from '@/components/ui';
import { Field, FormScreen } from '@/components/screens/account/FormScreen';
import { useTranslation } from '@/i18n';
import { accountService } from '@/services/account.service';
import { secondStepClosed } from '@/services/second-step-gate';
import { useAuthStore } from '@/store/authStore';
import { colors, radius, spacing } from '@/styles/tokens';
import { accountError } from '@/utils/accountError';

export default function SecondStepScreen() {
  usePreventScreenCapture('second-step');
  const router = useRouter();
  const queryClient = useQueryClient();
  const { t } = useTranslation();
  // The server asked for it: this person is an Admin of the company.
  const required = useLocalSearchParams<{ required?: string }>().required === '1';
  const { data: me, error: loadError, refetch } = useQuery({ queryKey: ['me'], queryFn: accountService.me });
  const [password, setPassword] = useState('');
  const [code, setCode] = useState('');
  const [setup, setSetup] = useState<{ secret: string; uri: string } | null>(null);
  const [codes, setCodes] = useState<string[] | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [sent, setSent] = useState(false);

  // They are shown once, so the way out is saying that they are saved.
  useEffect(() => {
    if (!codes) return;
    const listener = BackHandler.addEventListener('hardwareBackPress', () => true);
    return () => listener.remove();
  }, [codes]);

  const run = async (action: () => Promise<void>) => {
    if (loading) return;
    setLoading(true);
    setError(null);
    try { await action(); } catch (e) { setError(accountError(t, e)); } finally { setLoading(false); }
  };
  useEffect(() => secondStepClosed, []);
  // What was refused meanwhile is asked again.
  const leave = async () => { await queryClient.invalidateQueries(required ? undefined : { queryKey: ['me'] }); router.back(); };
  const resend = () => run(async () => { await accountService.resendVerification(me!.email); setSent(true); });
  const signOut = async () => { await useAuthStore.getState().signOut(); router.replace('/(auth)/login' as any); };

  const start = () => run(async () => { setSetup(await accountService.startSecondStep(password)); setPassword(''); });
  const confirm = () => run(async () => { setCodes((await accountService.confirmSecondStep(code.trim())).codes); });
  const turnOff = () => run(async () => { await accountService.disableSecondStep(password, code.trim()); await leave(); });

  const passwordField = <Field label={t('account.second_step.password')} value={password} onChangeText={setPassword} secureTextEntry autoComplete="current-password" />;
  const codeField = <Field label={t('account.second_step.code')} value={code} onChangeText={setCode} keyboardType={setup ? 'number-pad' : 'default'} autoComplete="one-time-code" />;

  if (codes) {
    return (
      <FormScreen header title={t('account.second_step.codes_title')} text={t('account.second_step.codes_text')}>
        <Stack.Screen options={{ headerBackVisible: false, gestureEnabled: false }} />
        <View style={styles.box}>{codes.map((c) => <Text key={c} style={styles.mono} selectable>{c}</Text>)}</View>
        <Button variant="secondary" label={t('account.second_step.save_codes')} onPress={() => { Share.share({ message: `Loqzen\n${codes.join('\n')}` }).catch(() => {}); }} />
        <Button label={t('account.second_step.codes_saved')} onPress={leave} />
      </FormScreen>
    );
  }
  if (setup) {
    return (
      <FormScreen header title={t('account.second_step.secret_title')} text={t('account.second_step.secret_text')} error={error}>
        <View style={styles.box}><Text style={styles.mono} selectable>{setup.secret.match(/.{1,4}/g)!.join(' ')}</Text></View>
        <Button variant="secondary" label={t('account.second_step.open_app')} onPress={() => { Linking.openURL(setup.uri).catch(() => {}); }} />
        {codeField}
        <Button label={t('account.second_step.confirm')} onPress={confirm} loading={loading} />
      </FormScreen>
    );
  }
  if (!me) return <FormScreen header title={t('account.second_step.title')} error={loadError ? accountError(t, loadError) : null}>{null}</FormScreen>;
  return me.secondStepOn ? (
    <FormScreen header title={t('account.second_step.title')} text={t('account.second_step.off_text')} error={error}>
      {passwordField}
      {codeField}
      <Button variant="danger" label={t('account.second_step.turn_off')} onPress={turnOff} loading={loading} />
    </FormScreen>
  ) : (
    <FormScreen header title={t('account.second_step.title')} text={`${required ? `${t('account.second_step.admins')}\n\n` : ''}${me.emailVerified ? t('account.second_step.intro') : t(sent ? 'account.security.resent' : 'account.security.unverified', { email: me.email })}`} error={error}>
      {me.emailVerified ? (
        <>
          {passwordField}
          <Button label={t('account.second_step.start')} onPress={start} loading={loading} />
        </>
      ) : (
        <>
          {!sent && <Button variant="secondary" label={t('account.security.resend')} onPress={resend} loading={loading} />}
          <Button label={t('account.second_step.confirmed')} onPress={() => { void refetch(); }} />
        </>
      )}
      {required && me.companies.length > 1 && <Button variant="ghost" label={t('account.company.change')} onPress={() => router.replace('/(auth)/company-select' as any)} />}
      {required && <Button variant="ghost" label={t('profile.sign_out')} onPress={signOut} />}
    </FormScreen>
  );
}

const styles = StyleSheet.create({
  box: { padding: spacing.lg, gap: spacing.sm, borderRadius: radius.lg, backgroundColor: colors.surface },
  mono: { fontFamily: 'monospace', fontSize: 17, letterSpacing: 1, color: colors.text, textAlign: 'center' },
});
