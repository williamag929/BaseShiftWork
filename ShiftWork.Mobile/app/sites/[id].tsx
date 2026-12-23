import { useEffect, useState } from 'react';
import { ActivityIndicator } from 'react-native';
import * as Clipboard from 'expo-clipboard';
import * as Haptics from 'expo-haptics';
import { useLocalSearchParams } from 'expo-router';
import { useQueryClient } from '@tanstack/react-query';
import { Panel, Quiet, Title } from '@/components/kit';
import { ManagePage } from '@/components/screens/manage/ManagePage';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { nfcTagLinksKey, useNfcTagLinks } from '@/hooks/queries';
import { useNfcAvailability } from '@/hooks/useNfcAvailability';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { nfcPunchService } from '@/services/nfc-punch.service';
import { nfcService } from '@/services/nfc.service';
import { useAuthStore } from '@/store/authStore';
import { colors } from '@/styles/tokens';

/** The site's NFC tag: written with this phone when it can, else the link to write it with something else. */
export default function SiteScreen() {
  const { t } = useTranslation();
  const toast = useToast();
  const client = useQueryClient();
  const companyId = useAuthStore((s) => s.companyId)!;
  const id = Number(useLocalSearchParams<{ id: string }>().id);
  const { data, isLoading, error } = useNfcTagLinks(companyId);
  const availability = useNfcAvailability();
  const [busy, setBusy] = useState(false);

  // Leaving the screen must disarm a pending write, or the next tag touched gets this site's link.
  useEffect(() => () => { nfcService.cancel(); }, []);

  const site = data?.find((l) => l.locationId === id);
  const url = site?.tagUrl;
  const writes = availability === 'ready' || availability === 'disabled';

  const create = async () => {
    setBusy(true);
    try {
      await nfcPunchService.createTagLink(companyId, id);
      await client.invalidateQueries({ queryKey: nfcTagLinksKey(companyId) });
    } catch {
      toast.error(t('sites.link_failed'));
    }
    setBusy(false);
  };
  const write = async () => {
    setBusy(true);
    try {
      await nfcService.writeTagUrl(url!, t('nfc.write_prompt'), false);
      Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success);
      toast.success(t('nfc.write_success', { site: site!.name }));
    } catch {
      toast.error(t('nfc.write_failed'));
    }
    setBusy(false);
  };
  const copy = async () => {
    await Clipboard.setStringAsync(url!);
    toast.success(t('sites.copied'));
  };

  return (
    <ManagePage back="/sites">
      {isLoading && <ActivityIndicator color={colors.primary} />}
      {!!error && <Quiet>{(error as any).statusCode === 403 ? t('nfc.write_managers_only') : t('sites.not_read')}</Quiet>}
      {!!data && !site && <Quiet>{t('sites.not_found')}</Quiet>}
      {!!site && (
        <>
          <Title title={site.name} text={t('sites.tag_text')} />
          {!url && <Button label={t('sites.create_link')} onPress={create} loading={busy} />}
          {!!url && (
            <>
              <Panel><Text selectable style={{ fontSize: 15, color: colors.text }}>{url}</Text></Panel>
              {availability === 'disabled' && <Quiet>{t('nfc.disabled')}</Quiet>}
              {availability === 'unsupported' && <Quiet>{t('sites.no_nfc')}</Quiet>}
              {writes && <Button label={t('sites.write')} onPress={write} loading={busy} disabled={availability !== 'ready'} />}
              {busy && writes && <Button variant="ghost" label={t('common.cancel')} onPress={() => { nfcService.cancel(); }} />}
              <Button variant={writes ? 'secondary' : 'primary'} label={t('sites.copy')} onPress={copy} />
            </>
          )}
        </>
      )}
    </ManagePage>
  );
}
