import { useRef, useState } from 'react';
import { ActivityIndicator } from 'react-native';
import { useLocalSearchParams } from 'expo-router';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Pair, Panel, Quiet, Title } from '@/components/kit';
import { ManagePage } from '@/components/screens/manage/ManagePage';
import { RolePicker } from '@/components/screens/manage/RolePicker';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { useAccess } from '@/hooks/useAccess';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { peopleService } from '@/services/people.service';
import { useAuthStore } from '@/store/authStore';
import { colors } from '@/styles/tokens';
import { peopleError } from '@/utils/peopleError';

export default function PersonScreen() {
  const { t } = useTranslation();
  const toast = useToast();
  const client = useQueryClient();
  const companyId = useAuthStore((s) => s.companyId)!;
  const personId = Number(useLocalSearchParams<{ id: string }>().id);
  const { can } = useAccess();
  const person = useQuery({ queryKey: ['person', companyId, personId], enabled: !!companyId, queryFn: () => peopleService.getPersonById(companyId, personId) });
  const status = useQuery({ queryKey: ['inviteStatus', companyId, personId], enabled: !!companyId, queryFn: () => peopleService.getInviteStatus(companyId, personId) });
  const [roles, setRoles] = useState<number[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const sending = useRef(false);
  const mayInvite = can('people.update') && can('roles.read');
  const state = status.data?.status;

  const send = async () => {
    if (sending.current) return;
    setError(roles.length ? null : t('staff.role_needed'));
    if (!roles.length) return;
    sending.current = true;
    setBusy(true);
    try {
      await peopleService.sendInvite(companyId, personId, roles);
      toast.success(t('staff.invite_sent'));
      await client.invalidateQueries({ queryKey: ['inviteStatus', companyId, personId] });
    } catch (e: any) {
      setError(peopleError(t, e, 'staff.invite_failed'));
    }
    sending.current = false;
    setBusy(false);
  };

  const p = person.data;
  const inactive = (p as { status?: string } | undefined)?.status === 'Inactive';
  return (
    <ManagePage back="/people">
      {person.isLoading && <ActivityIndicator color={colors.primary} />}
      {person.isError && <Quiet>{t('staff.not_read')}</Quiet>}
      {!!p && (
        <>
          <Title title={p.name} />
          <Panel>
            <Pair name={t('staff.email')} value={p.email || '–'} />
            <Pair name={t('staff.phone_name')} value={p.phoneNumber || '–'} />
            {!!p.employeeNumber && <Pair name={t('profile.employee_number')} value={p.employeeNumber} />}
            {!!state && <Pair name={t('staff.app')} value={t(`staff.app_${state.toLowerCase()}`)} />}
          </Panel>
          {inactive && <Quiet>{t('staff.inactive_person')}</Quiet>}
          {status.isError && <Quiet>{t('staff.invite_unknown')}</Quiet>}
          {!inactive && state !== 'Active' && !!state && mayInvite && (p.email ? (
            <>
              <RolePicker chosen={roles} onChange={setRoles} />
              {!!error && <Text style={{ fontSize: 15, color: colors.danger }} accessibilityRole="alert">{error}</Text>}
              <Button label={t(state === 'Pending' ? 'staff.invite_again' : 'staff.invite')} onPress={send} loading={busy} />
            </>
          ) : <Quiet>{t('staff.no_email')}</Quiet>)}
        </>
      )}
    </ManagePage>
  );
}
