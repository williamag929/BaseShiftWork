import { Choices } from './Choices';
import { Quiet } from '@/components/kit';
import { useAccess } from '@/hooks/useAccess';
import { useRoles } from '@/hooks/usePeopleSites';
import { useTranslation } from '@/i18n';
import { roleName } from '@/utils/roleName';

/** The roles the invited person gets when they accept, as on the web. */
export function RolePicker({ chosen, onChange }: { chosen: number[]; onChange: (roleIds: number[]) => void }) {
  const { t } = useTranslation();
  const { data, isError } = useRoles(true);
  const { can } = useAccess();
  if (isError) return <Quiet>{t('staff.roles_failed')}</Quiet>;
  if (!data) return <Quiet>{t('common.loading')}</Quiet>;
  // The server refuses a role with more access than the giver's, so those aren't offered.
  const mine = data.filter((r) => (r.permissions ?? []).every(can));
  if (!mine.length) return <Quiet>{t('staff.no_roles')}</Quiet>;
  return (
    <Choices many label={t('staff.roles')} chosen={chosen} options={mine.map((r) => ({ value: r.roleId, label: roleName(t, r.name) }))}
      onPress={(id) => onChange(chosen.includes(id) ? chosen.filter((x) => x !== id) : [...chosen, id])} />
  );
}
