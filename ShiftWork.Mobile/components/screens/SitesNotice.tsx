import { useQuery } from '@tanstack/react-query';
import { Panel, Quiet } from '@/components/kit';
import { Text } from '@/components/ui/Text';
import { useAccess } from '@/hooks/useAccess';
import { useTranslation } from '@/i18n';
import { apiClient } from '@/services/api-client';
import { useAuthStore } from '@/store/authStore';
import { colors } from '@/styles/tokens';

/** Why the lists of somebody who runs a crew are empty before they are given a site, and who can do that. */
export function SitesNotice() {
  const { t } = useTranslation();
  const { companyId, personId } = useAuthStore();
  const { can, manages } = useAccess();
  // An employee has only their own to see, and loses nothing for want of a site.
  const runs = manages || can('schedules.create') || can('shift-events.update');
  const { data } = useQuery({
    queryKey: ['my-sites', companyId, personId],
    enabled: !!companyId && runs,
    queryFn: () => apiClient.get<{ limited: boolean; siteIds: number[]; askNames: string[] }>(`/api/companies/${companyId}/users/me/sites`),
  });
  if (!runs || !data?.limited || data.siteIds.length > 0) return null;
  return (
    <Panel>
      <Text style={{ fontSize: 19, lineHeight: 25, fontFamily: 'IBMPlexSans-SemiBold', color: colors.text }}>{t('siteAccess.none_title')}</Text>
      <Quiet>{t('siteAccess.none_text')} {data.askNames.length ? t('siteAccess.ask', { names: data.askNames.join(', ') }) : t('siteAccess.ask_office')}</Quiet>
    </Panel>
  );
}
