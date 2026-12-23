import { ActivityIndicator } from 'react-native';
import { useRouter } from 'expo-router';
import { Quiet, Row, Rows, Title } from '@/components/kit';
import { ManagePage } from '@/components/screens/manage/ManagePage';
import { Button } from '@/components/ui';
import { useAccess } from '@/hooks/useAccess';
import { usePeople } from '@/hooks/usePeopleSites';
import { useTranslation } from '@/i18n';
import { colors } from '@/styles/tokens';

export default function PeopleScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const { can } = useAccess();
  const { data, isLoading, isError } = usePeople();
  return (
    <ManagePage back="/(tabs)/profile" toOpener>
      <Title title={t('staff.title')} />
      {can('people.create') && <Button label={t('staff.add')} onPress={() => router.push('/people/new' as any)} />}
      {isLoading && <ActivityIndicator color={colors.primary} />}
      {isError && <Quiet>{t('staff.not_read')}</Quiet>}
      {data?.length === 0 && <Quiet>{t('staff.none')}</Quiet>}
      {!!data?.length && (
        <Rows>
          {[...data].sort((a, b) => a.name.localeCompare(b.name)).map((p) => (
            <Row key={p.personId} title={p.name} text={p.email || p.phoneNumber} chip={p.status === 'Inactive' ? t('common.inactive') : null}
              onPress={() => router.push(`/people/${p.personId}` as any)} />
          ))}
        </Rows>
      )}
    </ManagePage>
  );
}
