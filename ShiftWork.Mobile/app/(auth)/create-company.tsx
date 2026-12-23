import { useEffect, useState } from 'react';
import { AccessibilityInfo, StyleSheet, View } from 'react-native';
import { useRouter } from 'expo-router';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { Field, FormError, FormScreen } from '@/components/screens/account/FormScreen';
import { useTranslation } from '@/i18n';
import { accountService } from '@/services/account.service';
import { colors, radius, spacing } from '@/styles/tokens';
import { accountError } from '@/utils/accountError';
import { loginSchema } from '@/utils/schemas/auth';
import { placeName, searchZones, timeThere } from '@/utils/place';

// The server sends nothing again within this time, and keeps only a hash of the link it sent.
const RESEND_SECONDS = 600;
/** Null when the phone does not say: a company set to UTC would count every day wrong without anybody noticing. */
const phoneZone = () => {
  const zone = Intl.DateTimeFormat().resolvedOptions().timeZone;
  return zone && zone !== 'Etc/Unknown' ? zone : null;
};
const clock = (seconds: number) => `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`;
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
  const [sentTo, setSentTo] = useState<string | null>(null);
  const [zone, setZone] = useState(phoneZone);
  const [search, setSearch] = useState<string | null>(null);
  // Counted against the clock: timers stop while the person is away reading the email.
  const [until, setUntil] = useState(0);
  const [now, setNow] = useState(() => Date.now());
  const wait = Math.max(0, Math.ceil((until - now) / 1000));

  useEffect(() => {
    if (!wait) return;
    const timer = setTimeout(() => setNow(Date.now()), 1000);
    return () => clearTimeout(timer);
  }, [wait, now]);

  const startWait = () => { const from = Date.now(); setNow(from); setUntil(from + RESEND_SECONDS * 1000); };
  const fail = (message: string) => { setError(message); AccessibilityInfo.announceForAccessibility(message); };

  const run = async (action: () => Promise<unknown>) => {
    if (loading) return;
    setLoading(true);
    setError(null);
    try { await action(); } catch (e) { fail(accountError(t, e)); } finally { setLoading(false); }
  };

  const create = () => {
    const missing = !name.trim() ? 'name_needed' : !isEmail(email) ? 'email_needed' : !company.trim() ? 'company_needed'
      : companyEmail !== null && !isEmail(companyEmail) ? 'company_email_needed' : !zone ? 'zone_needed' : null;
    if (missing) { fail(t(`create_company.${missing}`)); return; }
    const address = email.trim();
    // The server answers the same and sends nothing: the link already sent is the one to open.
    if (wait && address.toLowerCase() === sentTo?.toLowerCase()) { setError(null); setSent(true); return; }
    void run(async () => {
      await accountService.signUp({
        email: address, displayName: name.trim(), companyName: company.trim(), companyEmail: (companyEmail ?? email).trim(),
        timeZone: zone!, language: locale.slice(0, 2), ownerIsEmployee: true,
      });
      setSentTo(address);
      setSent(true);
      startWait();
    });
  };
  const resend = () => run(async () => { await accountService.resendVerification(sentTo!); startWait(); });
  const toSignIn = () => (router.canGoBack() ? router.back() : router.replace('/(auth)/login' as any));

  if (sent) {
    return (
      <FormScreen title={t('create_company.sent_title')} text={t('create_company.sent', { email: sentTo! })}>
        <Text style={s.step}>{t('create_company.resend_note')}</Text>
        <Button label={t('create_company.confirmed')} onPress={toSignIn} />
        <FormError error={error} />
        <Button variant="secondary" label={wait ? t('create_company.resend_wait', { time: clock(wait) }) : t('create_company.resend')} onPress={resend} disabled={wait > 0} loading={loading} />
        <Button variant="ghost" label={t('create_company.correct')} onPress={() => { setSent(false); setError(null); }} />
      </FormScreen>
    );
  }

  const first = sentTo !== null;
  const steps = [
    t('create_company.step_link', { email: email.trim() || t('create_company.your_email') }),
    t('create_company.step_company', { company: company.trim() || t('create_company.your_company') }),
    t('create_company.step_defaults'),
    t('create_company.step_safe'),
  ];
  const stands = (label: string, value: string) => <Text style={s.step}>{`${t(label)}: ${value.trim()}`}</Text>;

  return (
    <FormScreen title={t('create_company.title')}>
      {first && <Text style={s.step}>{t('create_company.stands')}</Text>}
      {first ? stands('create_company.name', name) : <Field label={t('create_company.name')} value={name} onChangeText={setName} autoCapitalize="words" autoComplete="name" />}
      <Field label={t('create_company.email')} value={email} onChangeText={setEmail} keyboardType="email-address" autoComplete="email" />
      {first ? stands('create_company.company', company) : <Field label={t('create_company.company')} value={company} onChangeText={setCompany} autoCapitalize="words" />}
      {first ? companyEmail !== null && stands('create_company.company_email', companyEmail)
        : companyEmail === null
          ? <Button variant="ghost" label={t('create_company.other_email')} onPress={() => setCompanyEmail('')} />
          : <Field label={t('create_company.company_email')} value={companyEmail} onChangeText={setCompanyEmail} keyboardType="email-address" />}
      <Text style={s.step}>{zone ? t('create_company.time_line', { place: placeName(zone, locale), time: timeThere(zone, locale) }) : t('create_company.zone_unknown')}</Text>
      {!first && search === null && <Button variant="ghost" label={t(zone ? 'create_company.change_zone' : 'create_company.choose_zone')} onPress={() => setSearch('')} />}
      {search !== null && (
        <View>
          <Field label={t('create_company.zone_search')} value={search} onChangeText={setSearch} />
          {searchZones(search, locale).map((option) => (
            <Button key={option} variant="ghost" label={placeName(option, locale)} onPress={() => { setZone(option); setSearch(null); setError(null); }} />
          ))}
        </View>
      )}
      <View style={s.plan}>
        <Text style={s.heading}>{t('create_company.what_happens')}</Text>
        {steps.map((step, i) => <Text key={i} style={s.step}>{`${i + 1}. ${step}`}</Text>)}
      </View>
      <FormError error={error} />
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
