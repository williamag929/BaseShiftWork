import { useRef, useState } from 'react';
import { StyleSheet, Switch, View } from 'react-native';
import { useLocalSearchParams, useRouter } from 'expo-router';
import { useQueryClient } from '@tanstack/react-query';
import { Input, Quiet, Title } from '@/components/kit';
import { ManagePage } from '@/components/screens/manage/ManagePage';
import { RolePicker } from '@/components/screens/manage/RolePicker';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { useAccess } from '@/hooks/useAccess';
import { peopleKey, usePeople } from '@/hooks/usePeopleSites';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { peopleService } from '@/services/people.service';
import { useAuthStore } from '@/store/authStore';
import { colors } from '@/styles/tokens';
import { peopleError } from '@/utils/peopleError';
import { isEmail, sameContact } from '@/utils/peopleSites';

type Errors = { name?: string; email?: string; phone?: string; roles?: string; form?: string };

export default function NewPersonScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const toast = useToast();
  const client = useQueryClient();
  const companyId = useAuthStore((s) => s.companyId)!;
  const { can } = useAccess();
  const { data: people } = usePeople();
  const params = useLocalSearchParams<{ name?: string; email?: string; phone?: string }>();
  const [name, setName] = useState(params.name ?? '');
  const [email, setEmail] = useState(params.email ?? '');
  const [phone, setPhone] = useState(params.phone ?? '');
  const [wants, setWants] = useState(true);
  const [roles, setRoles] = useState<number[]>([]);
  const [errors, setErrors] = useState<Errors>({});
  const [busy, setBusy] = useState(false);
  const sending = useRef(false);
  const mayInvite = can('people.update') && can('roles.read');
  const invite = mayInvite && wants;

  const save = async () => {
    if (sending.current) return;
    const same = sameContact(people ?? [], email, phone);
    const found: Errors = {
      name: name.trim() ? undefined : t('staff.name_needed'),
      email: !isEmail(email) ? t('staff.email_needed') : same === 'email' ? t('staff.email_taken') : undefined,
      phone: same === 'phone' ? t('staff.phone_taken') : undefined,
      roles: invite && !roles.length ? t('staff.role_needed') : undefined,
    };
    setErrors(found);
    if (Object.values(found).some(Boolean)) return;
    sending.current = true;
    setBusy(true);
    let personId: number;
    try {
      ({ personId } = await peopleService.addPerson(companyId, { name: name.trim(), email: email.trim(), phoneNumber: phone.trim() || null }));
    } catch (e: any) {
      const text = peopleError(t, e, 'staff.add_failed');
      setErrors(e?.code === 'person_email_taken' ? { email: text } : e?.code === 'person_phone_taken' ? { phone: text } : { form: text });
      sending.current = false;
      setBusy(false);
      return;
    }
    client.invalidateQueries({ queryKey: peopleKey(companyId) });
    if (!invite) {
      toast.success(t('staff.added', { name: name.trim() }));
      router.replace('/people' as any);
      return;
    }
    try {
      await peopleService.sendInvite(companyId, personId, roles);
      toast.success(t('staff.added_invited', { name: name.trim() }));
      router.replace('/people' as any);
    } catch (e: any) {
      // The person exists now: adding again would be refused, so go where only the invitation is left.
      toast.error(`${t('staff.added_not_invited')} ${peopleError(t, e, 'staff.invite_failed')}`, 6000);
      router.replace(`/people/${personId}` as any);
    }
  };

  return (
    <ManagePage back="/people">
      <Title title={t('staff.new')} />
      <Input label={t('staff.name')} value={name} onChangeText={setName} error={errors.name} autoCapitalize="words" />
      <Input label={t('staff.email')} value={email} onChangeText={setEmail} error={errors.email} keyboardType="email-address" autoCapitalize="none" autoCorrect={false} />
      <Input label={t('staff.phone')} value={phone} onChangeText={setPhone} error={errors.phone} keyboardType="phone-pad" />
      {mayInvite && (
        <View style={s.switch}>
          <Text style={s.switchText}>{t('staff.invite_too')}</Text>
          <Switch value={wants} onValueChange={setWants} accessibilityLabel={t('staff.invite_too')} />
        </View>
      )}
      {invite && <RolePicker chosen={roles} onChange={setRoles} />}
      {!!errors.roles && <Text style={s.error} accessibilityRole="alert">{errors.roles}</Text>}
      {!!errors.form && <Text style={s.error} accessibilityRole="alert">{errors.form}</Text>}
      <Button label={t(invite ? 'staff.add_invite' : 'staff.add')} onPress={save} loading={busy} />
      {!mayInvite && <Quiet>{t('staff.no_invite')}</Quiet>}
    </ManagePage>
  );
}

const s = StyleSheet.create({
  switch: { flexDirection: 'row', alignItems: 'center', gap: 12, minHeight: 48 },
  switchText: { flex: 1, fontSize: 16, color: colors.text },
  error: { fontSize: 15, color: colors.danger },
});
