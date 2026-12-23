import { Choices } from './Choices';
import { Quiet } from '@/components/kit';
import { useRoles } from '@/hooks/usePeopleSites';
import { useTranslation } from '@/i18n';

/** The roles the invited person gets when they accept, as on the web. */
export function RolePicker({ chosen, onChange }: { chosen: number[]; onChange: (roleIds: number[]) => void }) {
  const { t } = useTranslation();
  const { data, isError } = useRoles(true);
  if (isError) return <Quiet>{t('staff.roles_failed')}</Quiet>;
  if (!data) return <Quiet>{t('common.loading')}</Quiet>;
  return (
    <Choices label={t('staff.roles')} chosen={chosen} options={data.map((r) => ({ value: r.roleId, label: r.name }))}
      onPress={(id) => onChange(chosen.includes(id) ? chosen.filter((x) => x !== id) : [...chosen, id])} />
  );
}
