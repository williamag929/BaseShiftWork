import { useRef, useState } from 'react';
import { StyleSheet, Switch, View } from 'react-native';
import { useLocalSearchParams, useRouter } from 'expo-router';
import { useQueryClient } from '@tanstack/react-query';
import { Fact, Input, Panel, Quiet, Title } from '@/components/kit';
import { ManagePage } from '@/components/screens/manage/ManagePage';
import { RolePicker } from '@/components/screens/manage/RolePicker';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { useAccess } from '@/hooks/useAccess';
import { useLeaveGuard } from '@/hooks/useLeaveGuard';
import { peopleKey, usePeople } from '@/hooks/usePeopleSites';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { peopleService } from '@/services/people.service';
import { useAuthStore } from '@/store/authStore';
import { colors } from '@/styles/tokens';
import { peopleError } from '@/utils/peopleError';
import { emailOwner, isEmail, phoneOwner } from '@/utils/peopleSites';

type Errors = { name?: string; email?: string; roles?: string; form?: string };

export default function NewPersonScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const toast = useToast();
  const client = useQueryClient();
  const companyId = useAuthStore((s) => s.companyId)!;
  const { can } = useAccess();
  const { data: people, refetch } = usePeople();
  const params = useLocalSearchParams<{ name?: string; email?: string; phone?: string }>();
  const [name, setName] = useState(params.name ?? '');
  const [email, setEmail] = useState(params.email ?? '');
  const [phone, setPhone] = useState(params.phone ?? '');
  const [wants, setWants] = useState(true);
  const [roles, setRoles] = useState<number[]>([]);
  const [errors, setErrors] = useState<Errors>({});
  const [busy, setBusy] = useState(false);
  // The name of who has the same phone, empty when this manager may not see people, null when nobody does.
  const [shared, setShared] = useState<string | null>(null);
  const sending = useRef(false);
  // The answer to the last try never came: the person may already be there.
  const unsure = useRef(false);
  const saved = useLeaveGuard([name !== (params.name ?? ''), email !== (params.email ?? ''), phone !== (params.phone ?? '')].some(Boolean));
  const mayInvite = can('people.update') && can('roles.read');
  const invite = mayInvite && wants;

  const known = can('people.read') ? people ?? [] : [];

  /** Somebody who is already there is opened, where they can be invited. */
  const openPerson = (id: number, message: string) => {
    saved();
    client.invalidateQueries({ queryKey: peopleKey(companyId) });
    toast.success(message);
    router.replace(`/people/${id}` as any);
  };
  /** Looks for the person the last try may have made. */
  const madeIt = async () => {
    if (!can('people.read')) return false;
    const { data, isError } = await refetch();
    const found = isError ? undefined : emailOwner(data ?? [], email);
    if (found) openPerson(found.personId, t('staff.added', { name: found.name }));
    return !!found;
  };

  const save = async (anyway = false) => {
    if (sending.current) return;
    sending.current = true;
    if (unsure.current && (await madeIt())) return;
    sending.current = false;
    const taken = emailOwner(known, email);
    if (taken?.status === 'Inactive') {
      openPerson(taken.personId, t('staff.email_inactive'));
      return;
    }
    const found: Errors = {
      name: name.trim() ? undefined : t('staff.name_needed'),
      email: !isEmail(email) ? t('staff.email_needed') : taken ? t('staff.email_taken') : undefined,
      roles: invite && !roles.length ? t('staff.role_needed') : undefined,
    };
    setErrors(found);
    if (Object.values(found).some(Boolean)) return;
    const owner = phoneOwner(known, phone);
    if (owner && !anyway) {
      setShared(owner.name);
      return;
    }
    sending.current = true;
    setBusy(true);
    let personId: number;
    try {
      ({ personId } = await peopleService.addPerson(companyId, { name: name.trim(), email: email.trim(), phoneNumber: phone.trim() || null }, anyway));
    } catch (e: any) {
      const match: number | undefined = e?.data?.matchId;
      if (e?.statusCode === 0) {
        unsure.current = true;
        if (await madeIt()) return;
      }
      if (e?.code === 'person_email_taken' && match && (e.data.inactive || unsure.current)) {
        openPerson(match, e.data.inactive ? t('staff.email_inactive') : t('staff.added', { name: name.trim() }));
        return;
      }
      if (e?.code === 'person_phone_taken') {
        const fresh = can('people.read') ? (await refetch()).data ?? [] : [];
        setShared(phoneOwner(fresh, phone)?.name ?? '');
      } else {
        // A 403 here is about adding people, not about the roles of an invitation.
        const text = e?.statusCode === 403 ? t('staff.add_not_allowed') : peopleError(t, e, 'staff.add_failed');
        setErrors(e?.code === 'person_email_taken' || e?.code === 'person_email_invalid' ? { email: text } : { form: text });
      }
      sending.current = false;
      setBusy(false);
      return;
    }
    saved();
    client.invalidateQueries({ queryKey: peopleKey(companyId) });
    if (!invite) {
      toast.success(t('staff.added', { name: name.trim() }));
      router.dismissTo('/people' as any);
      return;
    }
    try {
      await peopleService.sendInvite(companyId, personId, roles);
      toast.success(t('staff.added_invited', { name: name.trim() }));
      router.dismissTo('/people' as any);
    } catch (e: any) {
      // The person exists now: adding again would be refused, so go where only the invitation is left.
      toast.error(`${t('staff.added_not_invited')} ${peopleError(t, e, 'staff.invite_failed')}`, 6000);
      router.replace(`/people/${personId}` as any);
    }
  };

  const marked = [errors.name && t('staff.name'), errors.email && t('staff.email'), errors.roles && t('staff.roles')].filter(Boolean).join(', ');

  return (
    <ManagePage back="/people">
      <Title title={t('staff.new')} />
      <Input label={t('staff.name')} value={name} onChangeText={setName} error={errors.name} autoCapitalize="words" />
      <Input label={t('staff.email')} value={email} onChangeText={(value) => { setEmail(value); unsure.current = false; }} error={errors.email} keyboardType="email-address" autoCapitalize="none" autoCorrect={false} />
      <Input label={t('staff.phone')} value={phone} onChangeText={(value) => { setPhone(value); setShared(null); }} keyboardType="phone-pad" />
      {mayInvite && (
        <View style={s.switch}>
          <Text style={s.switchText}>{t('staff.invite_too')}</Text>
          <Switch value={wants} onValueChange={setWants} accessibilityLabel={t('staff.invite_too')} />
        </View>
      )}
      {invite && <RolePicker chosen={roles} onChange={setRoles} />}
      {!!errors.roles && <Text style={s.error} accessibilityRole="alert">{errors.roles}</Text>}
      {!!marked && <Text style={s.error} accessibilityRole="alert">{t('staff.check_above', { what: marked })}</Text>}
      {!!errors.form && <Text style={s.error} accessibilityRole="alert">{errors.form}</Text>}
      {shared === null ? (
        <Button label={t(invite ? 'staff.add_invite' : 'staff.add')} onPress={() => save()} loading={busy} />
      ) : (
        <Panel>
          <Fact bad>{shared ? t('staff.phone_shared_named', { name: shared }) : t('staff.phone_shared')}</Fact>
          <Button label={t('staff.add_anyway')} onPress={() => save(true)} loading={busy} />
        </Panel>
      )}
      {!mayInvite && <Quiet>{t('staff.no_invite')}</Quiet>}
    </ManagePage>
  );
}

const s = StyleSheet.create({
  switch: { flexDirection: 'row', alignItems: 'center', gap: 12, minHeight: 48 },
  switchText: { flex: 1, fontSize: 16, color: colors.text },
  error: { fontSize: 15, color: colors.danger },
});
