import { useEffect, useState } from 'react';
import { StyleSheet, View } from 'react-native';
import { useRouter } from 'expo-router';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { Field, FormError, FormScreen } from '@/components/screens/account/FormScreen';
import { useToastStore } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { accountService } from '@/services/account.service';
import { clearDeletionSent, markDeletionSent } from '@/services/deletion-sent';
import { outbox, unreadableIsNew } from '@/services/punch-outbox';
import { wipeDevice, type Link } from '@/services/wipe';
import { useAuthStore } from '@/store/authStore';
import { colors, radius, spacing } from '@/styles/tokens';
import { accountError } from '@/utils/accountError';

const ERASED = ['account', 'contact', 'photos', 'places', 'documents', 'reasons', 'typed'] as const;
const KEPT = ['name', 'hours', 'shifts', 'signatures', 'answers'] as const;

/** Every employee record of this person, as this phone knows them: whose kept punches are theirs. */
const myLinks = (): Link[] => {
  const { companyId, personId, companies } = useAuthStore.getState();
  return [
    ...(personId ? [{ companyId, personId }] : []),
    ...companies.filter((c) => c.personId && !(c.companyId === companyId && c.personId === personId)).map((c) => ({ companyId: c.companyId, personId: c.personId! })),
  ];
};

function Points({ title, keys, prefix }: { title: string; keys: readonly string[]; prefix: string }) {
  const { t } = useTranslation();
  return (
    <View style={styles.card}>
      <Text style={styles.heading} accessibilityRole="header">{title}</Text>
      {keys.map((key) => (
        <View key={key} style={styles.row}>
          <Text style={styles.point} accessibilityElementsHidden importantForAccessibility="no">•</Text>
          <Text style={[styles.point, styles.pointText]}>{t(`${prefix}.${key}`)}</Text>
        </View>
      ))}
    </View>
  );
}

export default function DeleteAccountScreen() {
  const router = useRouter();
  const client = useQueryClient();
  const { t } = useTranslation();
  const { data, error: loadError, refetch } = useQuery({ queryKey: ['account-deletion'], queryFn: accountService.deletionPreview, staleTime: 0, gcTime: 0 });
  const [password, setPassword] = useState('');
  const [code, setCode] = useState('');
  const [confirming, setConfirming] = useState(false);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const ask = () => {
    const missing = !password ? 'account.delete.need_password' : data?.secondStepOn && !code.trim() ? 'account.error.code_required' : null;
    setError(missing && t(missing));
    if (!missing) setConfirming(true);
  };

  const remove = async () => {
    if (loading) return;
    setLoading(true);
    setError(null);
    const mine = myLinks();
    try {
      // What was punched without signal is payroll: it goes to the company before anything is deleted.
      await outbox.retryNow().catch(() => {});
      const left = outbox.getSnapshot().filter((p) => p.status === 'pending' && mine.some((m) => m.companyId === p.companyId && m.personId === p.personId));
      if (left.length) {
        // Punches are only sent for the company that is open: connecting does nothing for another one's.
        const { companyId, companies } = useAuthStore.getState();
        const other = left.every((p) => p.companyId !== companyId) ? companies.find((c) => c.companyId === left[0].companyId)?.name : undefined;
        setError(other ? t('account.delete.unsent_elsewhere', { company: other }) : t('account.delete.unsent'));
        return;
      }
      if (await unreadableIsNew()) {
        setError(t('account.delete.unreadable'));
        return;
      }
      await markDeletionSent(mine);
      await accountService.deleteAccount(password, data?.secondStepOn ? code.trim() : undefined);
      await wipeDevice(mine);
      client.clear();
      useToastStore.getState().show(t('account.delete.done'), 'success', 8_000);
      router.replace('/(auth)/login' as any);
    } catch (e: any) {
      // The server answered that nothing was deleted. Without an answer it stays remembered.
      if ((e?.statusCode >= 400 && e.statusCode < 500 && e.statusCode !== 401) || e?.statusCode === 502) await clearDeletionSent().catch(() => {});
      setError(accountError(t, e));
      // Something may stand in the way since this screen was read.
      if (e?.statusCode === 409) refetch();
    } finally {
      setLoading(false);
      setConfirming(false);
    }
  };

  // The account answers, so an earlier request whose answer was lost did not delete it.
  useEffect(() => { if (data) void clearDeletionSent({ olderThanMs: 120_000 }).catch(() => {}); }, [data]);

  const blocked = !!data?.blockers.length;
  return (
    <FormScreen header title={t('account.delete.title')} text={t('account.delete.intro')} error={loadError ? accountError(t, loadError) : null} toEnd={confirming || !!error}>
      {data && (
        <>
          {data.blockers.map((b) => (
            <Text key={`${b.code}-${b.companyName}`} style={styles.warning} accessibilityRole="alert">{t(`account.delete.blocked.${b.code}`, { company: b.companyName })}</Text>
          ))}
          {!blocked && data.closingCompanies.length > 0 && (
            <Text style={styles.warning}>{t('account.delete.closes', { company: data.closingCompanies.join(', ') })}</Text>
          )}
          {!!data.records?.length && (
            <View style={styles.card}>
              <Text style={styles.heading} accessibilityRole="header">{t('account.delete.records_title')}</Text>
              {data.records.map((r, i) => <Text key={i} style={styles.point}>{`${r.name} (${r.companyName})`}</Text>)}
            </View>
          )}
          <Points title={t('account.delete.erased_title')} keys={ERASED} prefix="account.delete.erased" />
          <Points title={t('account.delete.kept_title')} keys={KEPT} prefix="account.delete.kept" />
          {blocked ? (
            <Button variant="secondary" label={t('account.delete.check_again')} onPress={() => refetch()} />
          ) : (
            <>
              <Field label={t('account.delete.password')} value={password} onChangeText={(v) => { setPassword(v); setConfirming(false); }} secureTextEntry autoComplete="current-password" />
              {data.secondStepOn && <Field label={t('account.delete.code')} hint={t('account.delete.code_hint')} value={code} onChangeText={(v) => { setCode(v); setConfirming(false); }} autoComplete="one-time-code" />}
              <FormError error={error} />
              {confirming ? (
                <View style={styles.confirm}>
                  <Text style={styles.heading} accessibilityRole="alert">{t('account.delete.sure')}</Text>
                  <Button variant="danger" label={t('account.delete.confirm')} onPress={remove} loading={loading} />
                  <Button variant="secondary" label={t('common.cancel')} onPress={() => setConfirming(false)} disabled={loading} />
                </View>
              ) : (
                <Button variant="danger" label={t('account.delete.submit')} onPress={ask} />
              )}
            </>
          )}
        </>
      )}
    </FormScreen>
  );
}

const styles = StyleSheet.create({
  card: { gap: spacing.sm, padding: spacing.lg, borderRadius: radius.lg, backgroundColor: colors.surface },
  heading: { fontSize: 16, fontWeight: '700', color: colors.text },
  row: { flexDirection: 'row', gap: spacing.sm },
  point: { fontSize: 15, lineHeight: 22, color: colors.text },
  pointText: { flex: 1 },
  warning: { fontSize: 15, lineHeight: 22, fontWeight: '600', color: colors.text, backgroundColor: colors.warningLight, padding: spacing.lg, borderRadius: radius.lg },
  confirm: { gap: spacing.md, padding: spacing.lg, borderRadius: radius.lg, borderWidth: 2, borderColor: colors.danger },
});
