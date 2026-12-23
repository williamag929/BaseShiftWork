import { useRef, useState } from 'react';
import { StyleSheet, Switch, View } from 'react-native';
import * as Location from 'expo-location';
import { useLocalSearchParams, useRouter } from 'expo-router';
import { useQueryClient } from '@tanstack/react-query';
import { Input, Quiet, Title } from '@/components/kit';
import { Choices } from '@/components/screens/manage/Choices';
import { ManagePage } from '@/components/screens/manage/ManagePage';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { nfcTagLinksKey } from '@/hooks/queries';
import { sitesKey, useSites } from '@/hooks/usePeopleSites';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { locationService } from '@/services/location.service';
import { useAuthStore } from '@/store/authStore';
import { colors } from '@/styles/tokens';
import { apiError } from '@/utils/apiError';
import { parsePosition, phoneTimeZone, siteNameTaken, timeZoneChoices } from '@/utils/peopleSites';

type Errors = { name?: string; address?: string; position?: string; radius?: string; form?: string };

export default function NewSiteScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const toast = useToast();
  const client = useQueryClient();
  const companyId = useAuthStore((s) => s.companyId)!;
  const { data: sites } = useSites();
  const params = useLocalSearchParams<{ name?: string }>();
  const [name, setName] = useState(params.name ?? '');
  const [position, setPosition] = useState('');
  const [address, setAddress] = useState({ address: '', city: '', state: '', zipCode: '', country: '' });
  const [radius, setRadius] = useState('100');
  const [zone, setZone] = useState(phoneTimeZone);
  const [requireNfc, setRequireNfc] = useState(false);
  const [errors, setErrors] = useState<Errors>({});
  const [busy, setBusy] = useState(false);
  const [finding, setFinding] = useState(false);
  const sending = useRef(false);

  const here = async () => {
    setFinding(true);
    setErrors((e) => ({ ...e, position: undefined }));
    try {
      const { status } = await Location.requestForegroundPermissionsAsync();
      if (status !== 'granted') {
        setErrors((e) => ({ ...e, position: t('sites.no_permission') }));
        return;
      }
      const { coords } = await Location.getCurrentPositionAsync({ accuracy: Location.Accuracy.High });
      setPosition(`${+coords.latitude.toFixed(6)}, ${+coords.longitude.toFixed(6)}`);
      // The street is a convenience: without signal the position is still good and the address is typed.
      const [found] = await Location.reverseGeocodeAsync(coords).catch(() => []);
      if (found) {
        const read = {
          address: [found.streetNumber, found.street].filter(Boolean).join(' '),
          city: found.city ?? '', state: found.region ?? '', zipCode: found.postalCode ?? '', country: found.country ?? '',
        };
        setAddress((typed) => (typed.address.trim() ? typed : read));
      }
    } catch {
      setErrors((e) => ({ ...e, position: t('sites.no_position') }));
    } finally {
      setFinding(false);
    }
  };

  const save = async () => {
    if (sending.current) return;
    const point = parsePosition(position);
    const meters = Number(radius);
    const found: Errors = {
      name: !name.trim() ? t('sites.name_needed') : siteNameTaken(sites ?? [], name) ? t('sites.name_taken') : undefined,
      address: address.address.trim() ? undefined : t('sites.address_needed'),
      position: point ? undefined : t('sites.position_needed'),
      radius: Number.isInteger(meters) && meters > 0 ? undefined : t('sites.radius_needed'),
    };
    setErrors(found);
    if (Object.values(found).some(Boolean)) return;
    sending.current = true;
    setBusy(true);
    try {
      const site = await locationService.createLocation(companyId, {
        name: name.trim(), ...address, geoCoordinates: point!, ratioMax: meters, timeZone: zone, requireNfc,
      });
      client.invalidateQueries({ queryKey: sitesKey(companyId) });
      client.invalidateQueries({ queryKey: nfcTagLinksKey(companyId) });
      toast.success(t('sites.added', { name: name.trim() }));
      router.replace(`/sites/${site.locationId}` as any);
    } catch (e: any) {
      setErrors({ form: e?.statusCode === 403 ? t('sites.not_allowed') : apiError(t, e, 'sites.add_failed') });
      sending.current = false;
      setBusy(false);
    }
  };

  const field = (key: keyof typeof address, label: string, error?: string) => (
    <Input label={label} value={address[key]} onChangeText={(value) => setAddress((a) => ({ ...a, [key]: value }))} error={error} />
  );

  return (
    <ManagePage back="/sites">
      <Title title={t('sites.new')} />
      <Input label={t('sites.name')} value={name} onChangeText={setName} error={errors.name} autoCapitalize="words" />
      <Button variant="secondary" label={t('sites.here')} onPress={here} loading={finding} />
      <Input label={t('sites.position')} value={position} onChangeText={setPosition} error={errors.position} keyboardType="numbers-and-punctuation" placeholder="25.761700, -80.191800" />
      {field('address', t('sites.address'), errors.address)}
      {field('city', t('sites.city'))}
      {field('state', t('sites.state'))}
      {field('zipCode', t('sites.zip'))}
      {field('country', t('sites.country'))}
      <Input label={t('sites.radius')} value={radius} onChangeText={setRadius} error={errors.radius} keyboardType="number-pad" />
      <Choices label={t('sites.zone')} chosen={[zone]} options={timeZoneChoices().map((z) => ({ value: z, label: z }))} onPress={setZone} />
      <View style={s.switch}>
        <Text style={s.switchText}>{t('sites.require_tag')}</Text>
        <Switch value={requireNfc} onValueChange={setRequireNfc} accessibilityLabel={t('sites.require_tag')} />
      </View>
      {!!errors.form && <Text style={s.error} accessibilityRole="alert">{errors.form}</Text>}
      <Button label={t('sites.add')} onPress={save} loading={busy} />
      <Quiet>{t('sites.next_tag')}</Quiet>
    </ManagePage>
  );
}

const s = StyleSheet.create({
  switch: { flexDirection: 'row', alignItems: 'center', gap: 12, minHeight: 48 },
  switchText: { flex: 1, fontSize: 16, color: colors.text },
  error: { fontSize: 15, color: colors.danger },
});
