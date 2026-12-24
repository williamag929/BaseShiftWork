import { useEffect, useRef, useState } from 'react';
import { ActivityIndicator, Alert } from 'react-native';
import * as Clipboard from 'expo-clipboard';
import * as Haptics from 'expo-haptics';
import { useLocalSearchParams } from 'expo-router';
import { useQueryClient } from '@tanstack/react-query';
import { Fact, Panel, Quiet, Title } from '@/components/kit';
import { ManagePage } from '@/components/screens/manage/ManagePage';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { nfcTagLinksKey, useNfcTagLinks } from '@/hooks/queries';
import { useAccess } from '@/hooks/useAccess';
import { useNfcAvailability } from '@/hooks/useNfcAvailability';
import { sitesKey, useSites } from '@/hooks/usePeopleSites';
import { phoneFix } from '@/hooks/useSitePlace';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { nfcPunchService } from '@/services/nfc-punch.service';
import { locationService } from '@/services/location.service';
import { nfcService } from '@/services/nfc.service';
import { useAuthStore } from '@/store/authStore';
import { phoneTimeZone, placeName, sameClock, zoneOf } from '@/utils/place';
import { colors } from '@/styles/tokens';
import { apiError } from '@/utils/apiError';

/** The site's NFC tag: written with this phone when it can, else the link to write it with something else. */
export default function SiteScreen() {
  const { t, locale } = useTranslation();
  const toast = useToast();
  const client = useQueryClient();
  const companyId = useAuthStore((s) => s.companyId)!;
  const id = Number(useLocalSearchParams<{ id: string }>().id);
  const { data, isLoading, error } = useNfcTagLinks(companyId);
  const availability = useNfcAvailability();
  const { can } = useAccess();
  const [busy, setBusy] = useState(false);
  // Android reports a cancelled write as a plain failure.
  const gaveUp = useRef(false);

  // Leaving the screen must disarm a pending write, or the next tag touched gets this site's link.
  useEffect(() => () => { nfcService.cancel(); }, []);

  const { data: sites } = useSites();
  const whole = sites?.find((l) => l.locationId === id);
  const [placeProblem, setPlaceProblem] = useState<string | null>(null);
  const [placing, setPlacing] = useState(false);
  const [zoneDoubt, setZoneDoubt] = useState<{ place: string; kept: string } | null>(null);

  const site = data?.find((l) => l.locationId === id);
  const url = site?.tagUrl;
  const writes = availability === 'ready' || availability === 'disabled';

  const link = async (make: 'createTagLink' | 'replaceTagLink') => {
    setBusy(true);
    try {
      await nfcPunchService[make](companyId, id);
      await client.invalidateQueries({ queryKey: nfcTagLinksKey(companyId) });
    } catch {
      toast.error(t('sites.link_failed'));
    }
    setBusy(false);
  };
  const replace = () => Alert.alert(t('sites.replace_title'), t('sites.replace_text'), [
    { text: t('common.cancel'), style: 'cancel' },
    { text: t('sites.replace'), style: 'destructive', onPress: () => link('replaceTagLink') },
  ]);
  const write = async () => {
    gaveUp.current = false;
    setBusy(true);
    try {
      await nfcService.writeTagUrl(url!, t('nfc.write_prompt'), false);
      Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success);
      toast.success(t('nfc.write_success', { site: site!.name }));
    } catch (e) {
      if (!gaveUp.current && !nfcService.cancelled?.(e)) toast.error(t('nfc.write_failed'));
    }
    setBusy(false);
  };
  const copy = async () => {
    await Clipboard.setStringAsync(url!);
    toast.success(t('sites.copied'));
  };

  const setHere = async () => {
    setPlacing(true);
    setPlaceProblem(null);
    const fix = await phoneFix();
    if ('problem' in fix) {
      setPlaceProblem(fix.problem === 'coarse' ? t('sites.coarse_here', { meters: fix.meters }) : t(`sites.${fix.problem}_here`));
    } else {
      try {
        await locationService.setPlace(companyId, id, fix.coords);
        await client.invalidateQueries({ queryKey: sitesKey(companyId) });
        toast.success(t('sites.set_done'));
        const there = zoneOf(fix.coords);
        const kept = whole?.timeZone || phoneTimeZone();
        if (!sameClock(there, kept)) setZoneDoubt({ place: there, kept });
      } catch (e) {
        setPlaceProblem(apiError(t, e, 'sites.set_failed'));
      }
    }
    setPlacing(false);
  };
  // Nothing tells the phone it is at the site: only the person can.
  const askHere = () => Alert.alert(t('sites.set_title', { site: site!.name }), t('sites.set_text'), [
    { text: t('common.cancel'), style: 'cancel' },
    { text: t('sites.set_yes'), onPress: setHere },
  ]);

  return (
    <ManagePage back="/sites">
      {isLoading && <ActivityIndicator color={colors.primary} />}
      {!!error && <Quiet>{(error as any).statusCode === 403 ? t('nfc.write_managers_only') : t('sites.not_read')}</Quiet>}
      {!!data && !site && <Quiet>{t('sites.inactive')}</Quiet>}
      {!!site && (
        <>
          <Title title={site.name} text={t('sites.tag_text')} />
          {!!whole && !whole.geoCoordinates && (
            <Panel>
              <Fact bad>{t('sites.no_place')}</Fact>
              <Fact>{t('sites.without_text')}</Fact>
              {can('locations.update')
                ? <Button label={t('sites.here')} onPress={askHere} loading={placing} />
                : <Fact>{t('sites.no_place_ask')}</Fact>}
              {!!placeProblem && <Text style={{ fontSize: 15, color: colors.danger }} accessibilityRole="alert">{placeProblem}</Text>}
            </Panel>
          )}
          {!!zoneDoubt && (
            <Panel><Fact bad>{t('sites.check_time_site', { place: placeName(zoneDoubt.place, locale), kept: placeName(zoneDoubt.kept, locale) })}</Fact></Panel>
          )}
          {!url && <Button label={t('sites.create_link')} onPress={() => link('createTagLink')} loading={busy} />}
          {!!url && (
            <>
              <Panel><Text selectable style={{ fontSize: 15, color: colors.text }}>{url}</Text></Panel>
              {availability === 'disabled' && <Quiet>{t('nfc.disabled')}</Quiet>}
              {availability === 'unsupported' && <Quiet>{t('sites.no_nfc')}</Quiet>}
              {writes && <Button label={t('sites.write')} onPress={write} loading={busy} disabled={availability !== 'ready'} />}
              {busy && writes && <Button variant="ghost" label={t('common.cancel')} onPress={() => { gaveUp.current = true; nfcService.cancel(); }} />}
              <Button variant={writes ? 'secondary' : 'primary'} label={t('sites.copy')} onPress={copy} />
              {can('locations.update') && <Button variant="ghost" label={t('sites.replace')} onPress={replace} disabled={busy} />}
            </>
          )}
        </>
      )}
    </ManagePage>
  );
}
