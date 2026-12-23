import { ActivityIndicator } from 'react-native';
import { useRouter } from 'expo-router';
import { Quiet, Row, Rows, Title } from '@/components/kit';
import { ManagePage } from '@/components/screens/manage/ManagePage';
import { Button } from '@/components/ui';
import { useAccess } from '@/hooks/useAccess';
import { useSites } from '@/hooks/usePeopleSites';
import { useTranslation } from '@/i18n';
import { colors } from '@/styles/tokens';

export default function SitesScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const { can } = useAccess();
  const { data, isLoading, isError } = useSites();
  return (
    <ManagePage back="/(tabs)/profile" toOpener>
      <Title title={t('sites.title')} />
      {can('locations.create') && <Button label={t('sites.add')} onPress={() => router.push('/sites/new' as any)} />}
      {isLoading && <ActivityIndicator color={colors.primary} />}
      {isError && <Quiet>{t('sites.not_read')}</Quiet>}
      {data?.length === 0 && <Quiet>{t('sites.none')}</Quiet>}
      {!!data?.length && (
        <Rows>
          {[...data].sort((a, b) => a.name.localeCompare(b.name)).map((site) => (
            <Row key={site.locationId} icon="location-outline" title={site.name} text={[site.address, site.city].filter(Boolean).join(', ')}
              onPress={can('locations.update') ? () => router.push(`/sites/${site.locationId}` as any) : undefined} />
          ))}
        </Rows>
      )}
    </ManagePage>
  );
}
