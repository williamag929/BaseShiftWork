import { useCallback, useEffect, useState, type ComponentProps } from 'react';
import { ActivityIndicator } from 'react-native';
import { useRouter } from 'expo-router';
import type { Ionicons } from '@expo/vector-icons';
import { Input, Page, Quiet, Row, Rows, Title } from '@/components/kit';
import { Button } from '@/components/ui';
import { useAccess } from '@/hooks/useAccess';
import { useTranslation } from '@/i18n';
import { documentService, type Document } from '@/services/document.service';
import { useAuthStore } from '@/store/authStore';
import { colors } from '@/styles/tokens';
import { labelOf } from '@/utils/labels';

const TYPE_ICON: Record<string, ComponentProps<typeof Ionicons>['name']> = {
  SafetyDataSheet: 'warning-outline',
  FloorPlan:       'map-outline',
  Manual:          'book-outline',
  Policy:          'shield-outline',
  Procedure:       'list-outline',
};

export default function DocumentsScreen() {
  const router = useRouter();
  const { companyId } = useAuthStore();
  const { manages } = useAccess();
  const { t } = useTranslation();

  const [documents, setDocuments] = useState<Document[]>([]);
  const [loading, setLoading]     = useState(true);
  const [refreshing, setRefreshing] = useState(false);
  const [error, setError]         = useState<string | null>(null);
  const [search, setSearch]       = useState('');

  const load = useCallback(async (silent = false) => {
    if (!silent) setLoading(true);
    setError(null);
    try {
      const data = await documentService.getDocuments(companyId, undefined, undefined, search || undefined);
      setDocuments(data);
    } catch {
      setError(t('documents.load_failed'));
    } finally {
      setLoading(false);
      setRefreshing(false);
    }
  }, [companyId, search]);

  useEffect(() => { load(); }, [companyId]);

  const onRefresh = () => { setRefreshing(true); load(true); };

  const openDocument = (doc: Document) => {
    router.push(`/documents/${doc.documentId}` as any);
  };

  return (
    <Page back={manages ? '/(tabs)/dashboard' : '/(tabs)/profile'} refreshing={refreshing} onRefresh={onRefresh}>
      <Title title={t('documents.title')} />
      <Input label={t('documents.search')} value={search} onChangeText={setSearch} onSubmitEditing={() => load()} returnKeyType="search" autoCorrect={false} />
      {!!error && !loading && <><Quiet>{error}</Quiet><Button variant="secondary" label={t('common.try_again')} onPress={() => load()} /></>}
      {loading ? <ActivityIndicator color={colors.primary} /> : !error && (
        documents.length ? (
          <Rows>
            {documents.map((d) => <Row key={d.documentId} icon={TYPE_ICON[d.type] ?? 'document-outline'} title={d.title} text={`${labelOf(t, 'document_type', d.type)}, ${labelOf(t, 'access', d.accessLevel).toLowerCase()}`} onPress={() => openDocument(d)} />)}
          </Rows>
        ) : <Quiet>{t('documents.empty_msg')}</Quiet>
      )}
    </Page>
  );
}
