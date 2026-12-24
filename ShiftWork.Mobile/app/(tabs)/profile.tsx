import { useState } from 'react';
import { Alert, Image, Linking, StyleSheet, View } from 'react-native';
import { useRouter } from 'expo-router';
import Constants from 'expo-constants';
import { H2, Page, Quiet, Row, Rows, Title } from '@/components/kit';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { AccountRows } from '@/components/screens/profile/AccountEntry';
import { numberText } from '@/components/planning';
import { useMyHours } from '@/hooks/useMyHours';
import { useAccess } from '@/hooks/useAccess';
import { useToast } from '@/hooks/useToast';
import { usePtoBalance } from '@/hooks/useContent';
import { useTranslation, type SupportedLocale } from '@/i18n';
import { myProfileService } from '@/services/my-profile.service';
import { useAuthStore } from '@/store/authStore';
import { colors } from '@/styles/tokens';
import { formatDay } from '@/utils/date.utils';
import { useWaitingPunches } from '@/hooks/useWaitingPunches';

export default function ProfileScreen() {
  const { t, locale, setLocale } = useTranslation();
  const router = useRouter();
  const { companyId, personId, name, photoUrl, companies, signOut } = useAuthStore();
  const { can, manages } = useAccess();
  const adds = can('people.create') || can('people.update');
  const builds = can('locations.create') || can('locations.update');
  const { week, savedAt, lastKnownKey } = useMyHours();
  const toast = useToast();
  const { data: balance } = usePtoBalance();
  const [leaving, setLeaving] = useState(false);
  const company = companies.find((c) => c.companyId === companyId)?.name;
  const extra = (Constants.expoConfig?.extra ?? {}) as Record<string, string | undefined>;
  const link = (key: string) => (locale === 'es' && extra[`${key}Es`]) || extra[key];

  const speak = (code: SupportedLocale) => {
    setLocale(code);
    // The server keeps it for notifications and other devices; without signal the phone still changes.
    if (companyId && personId) myProfileService.update(companyId, { preferredLanguage: code }).catch(() => toast.error(t('profile.language_not_saved')));
  };
  const unsent = useWaitingPunches(companyId, personId).some((x) => x.status === 'pending');
  const leave = () => Alert.alert(t('profile.sign_out'), unsent ? t('punch.sign_out_waiting') : undefined, [
    { text: t('common.cancel'), style: 'cancel' },
    { text: t('profile.sign_out'), style: 'destructive', onPress: async () => { setLeaving(true); await signOut(); router.replace('/(auth)/login' as any); } },
  ]);

  return (
    <Page back={manages ? '/(tabs)/dashboard' : undefined}>
      <View style={s.who}>
        {photoUrl ? <Image source={{ uri: photoUrl }} style={s.face} accessibilityIgnoresInvertColors /> : <View style={[s.face, s.letter]}><Text style={s.letterText}>{(name ?? '?').charAt(0).toUpperCase()}</Text></View>}
        <View style={{ flex: 1 }}><Title title={name || t('profile.no_name')} text={company} /></View>
      </View>
      <Rows>
        <Row title={t('profile.hours_week')} text={savedAt ? t(lastKnownKey, { when: formatDay(new Date(savedAt)) }) : null}
          value={week ? numberText(week.worked) : '–'} onPress={() => router.navigate('/(tabs)/my-hours' as any)} />
        <Row title={t('hand.time_off_mine')} value={balance === undefined ? '–' : t('time_off.balance_hours', { value: Math.round(balance * 100) / 100 })} onPress={() => router.navigate('/(tabs)/time-off-request' as any)} />
      </Rows>
      {(adds || builds) && (
        <>
          <H2>{t('profile.company')}</H2>
          <Rows>
            {adds && <Row icon="people-outline" title={t('staff.title')} text={t('staff.row')} onPress={() => router.push('/people' as any)} />}
            {builds && <Row icon="location-outline" title={t('sites.title')} text={t('sites.row')} onPress={() => router.push('/sites' as any)} />}
          </Rows>
        </>
      )}
      <Rows>
        <Row icon="document-text-outline" title={t('documents.title')} onPress={() => router.navigate('/(tabs)/documents' as any)} />
        <Row icon="person-outline" title={t('profile.my_data')} text={t('profile.my_data_text')} onPress={() => router.navigate('/(tabs)/my-data' as any)} />
        <AccountRows />
      </Rows>
      <View style={s.pair}>
        <Button style={s.half} variant={locale === 'en' ? 'primary' : 'secondary'} label="English" onPress={() => speak('en')} />
        <Button style={s.half} variant={locale === 'es' ? 'primary' : 'secondary'} label="Español" onPress={() => speak('es')} />
      </View>
      <Rows>
        {!!link('privacyPolicyUrl') && <Row title={t('profile.privacy_policy')} onPress={() => Linking.openURL(link('privacyPolicyUrl')!)} />}
        {!!link('termsUrl') && <Row title={t('profile.terms_of_service')} onPress={() => Linking.openURL(link('termsUrl')!)} />}
      </Rows>
      <Button variant="ghost" label={t('profile.sign_out')} onPress={leave} loading={leaving} />
      <Quiet>{t('profile.footer')}</Quiet>
    </Page>
  );
}

const s = StyleSheet.create({
  who: { flexDirection: 'row', alignItems: 'center', gap: 14 },
  face: { width: 60, height: 60, borderRadius: 30 },
  letter: { backgroundColor: colors.primary, alignItems: 'center', justifyContent: 'center' },
  letterText: { fontSize: 22, fontWeight: '600', color: colors.onPrimary },
  pair: { flexDirection: 'row', gap: 10 },
  half: { flex: 1 },
});
