import { useRef, useState } from 'react';
import { Platform, StyleSheet, Switch, View } from 'react-native';
import { useLocalSearchParams, useRouter } from 'expo-router';
import { useQueryClient } from '@tanstack/react-query';
import { Fact, Input, Panel, Quiet, Row, Rows, Title } from '@/components/kit';
import { Choices } from '@/components/screens/manage/Choices';
import { ManagePage } from '@/components/screens/manage/ManagePage';
import { type Change, WhereSummary } from '@/components/screens/manage/WhereSummary';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { nfcTagLinksKey } from '@/hooks/queries';
import { useAccess } from '@/hooks/useAccess';
import { useLeaveGuard } from '@/hooks/useLeaveGuard';
import { sitesKey, useSites } from '@/hooks/usePeopleSites';
import { type Address, useSitePlace } from '@/hooks/useSitePlace';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { locationService } from '@/services/location.service';
import { useAuthStore } from '@/store/authStore';
import { colors } from '@/styles/tokens';
import { apiError } from '@/utils/apiError';
import { siteNameTaken } from '@/utils/peopleSites';
import { decimalFrom, numberText } from '@/utils/numbers';
import { placeName, sameZone, searchZones, timeThere } from '@/utils/place';

const DISTANCES = { building: 50, block: 100, yard: 250 } as const;
type Distance = keyof typeof DISTANCES | 'other';
type Errors = { name?: string; address?: string; position?: string; radius?: string; time?: string; form?: string };

export default function NewSiteScreen() {
  const { t, locale } = useTranslation();
  const router = useRouter();
  const toast = useToast();
  const client = useQueryClient();
  const companyId = useAuthStore((s) => s.companyId)!;
  const { data: sites, refetch } = useSites();
  const { can } = useAccess();
  const params = useLocalSearchParams<{ name?: string; address?: string }>();
  const place = useSitePlace();
  const [name, setName] = useState(params.name ?? '');
  const [line, setLine] = useState(params.address ?? '');
  const [distance, setDistance] = useState<Distance>('block');
  const [other, setOther] = useState('');
  const [city, setCity] = useState('');
  const [open, setOpen] = useState<Partial<Record<Change, boolean>>>({});
  const [requireNfc, setRequireNfc] = useState(false);
  const [errors, setErrors] = useState<Errors>({});
  const [busy, setBusy] = useState(false);
  const sending = useRef(false);
  // The answer to the last try never came: the site may already be there.
  const unsure = useRef(false);
  const saved = useLeaveGuard(!!(line !== (params.address ?? '') || place.shown || (name.trim() && name !== params.name)));

  const meters = distance === 'other' ? decimalFrom(other) ?? 0 : DISTANCES[distance];
  const distanceName = (key: Distance) => (key === 'other' ? t('sites.other') : t(`sites.${key}`, { meters: DISTANCES[key] }));
  const toggle = (key: Change) => setOpen((o) => ({ ...o, [key]: !o[key] }));
  // An inactive site's name is free again, as the server has it.
  const inUse = (list: typeof sites) => (list ?? []).filter((s) => s.status !== 'Inactive');
  const written = [place.address.address, place.address.city, place.address.state].filter(Boolean).join(', ');

  const openSite = (id: number, message: string) => {
    saved();
    client.invalidateQueries({ queryKey: sitesKey(companyId) });
    client.invalidateQueries({ queryKey: nfcTagLinksKey(companyId) });
    toast.success(message);
    // The next screen only makes and writes the tag, which takes the right to change sites.
    if (can('locations.update')) router.replace(`/sites/${id}` as any);
    else router.dismissTo('/sites' as any);
  };
  /** The site the last try made, if it did. */
  const madeIt = async () => {
    const { data, isError } = await refetch();
    if (isError) return false;
    const found = inUse(data).find((s) => siteNameTaken([s], name));
    if (found) openSite(found.locationId, t('sites.added', { name: name.trim() }));
    return !!found;
  };

  const save = async () => {
    if (sending.current) return;
    sending.current = true;
    if (unsure.current && (await madeIt())) return;
    sending.current = false;
    const found: Errors = {
      name: !name.trim() ? t('sites.name_needed') : siteNameTaken(inUse(sites), name) ? t('sites.name_taken') : undefined,
      address: place.address.address.trim() ? undefined : t('sites.address_needed'),
      position: place.point ? undefined : t('sites.position_needed'),
      radius: Number.isInteger(meters) && meters >= 30 && meters <= 5000 ? undefined : t('sites.radius_needed'),
    };
    setErrors(found);
    if (found.address || found.position) setOpen((o) => ({ ...o, address: true }));
    if (found.radius) setOpen((o) => ({ ...o, distance: true }));
    if (Object.values(found).some(Boolean)) return;
    // A typed point is shown as a place first, and saved on the next press.
    if (place.needsCheck()) {
      sending.current = true;
      setBusy(true);
      await place.check(meters);
      sending.current = false;
      setBusy(false);
      return;
    }
    sending.current = true;
    setBusy(true);
    try {
      const site = await locationService.createLocation(companyId, {
        name: name.trim(), ...place.address, geoCoordinates: place.point!, ratioMax: meters, timeZone: place.zone, requireNfc,
      });
      openSite(site.locationId, t('sites.added', { name: name.trim() }));
    } catch (e: any) {
      if (e?.statusCode === 0) {
        unsure.current = true;
        if (await madeIt()) return;
      }
      if (e?.code === 'location_name_taken') {
        if (unsure.current && (await madeIt())) return;
        setErrors({ name: t('sites.name_taken') });
      } else if (e?.code === 'location_timezone_invalid') {
        setErrors({ time: t('sites.zone_invalid') });
        setOpen((o) => ({ ...o, time: true }));
      } else if (e?.code === 'location_radius_invalid') {
        setErrors({ radius: t('sites.radius_needed') });
        setOpen((o) => ({ ...o, distance: true }));
      } else {
        setErrors({ form: e?.statusCode === 403 ? t('sites.not_allowed') : apiError(t, e, 'sites.add_failed') });
      }
      sending.current = false;
      setBusy(false);
    }
  };

  const field = (key: keyof Address, label: string, error?: string) => (
    <Input label={label} value={place.address[key]} onChangeText={(value) => place.setAddress((a) => ({ ...a, [key]: value }))} error={error} />
  );
  const problem = !!place.problem && <Text style={s.error} accessibilityRole="alert">{place.problem}</Text>;
  // By the button too, where the eyes are when it does nothing.
  const marked = [errors.name && t('sites.name'), errors.address && t('sites.address'), errors.position && t('sites.position_name'), errors.radius && t('sites.distance_label'), errors.time && t('sites.time_label')]
    .filter(Boolean).join(', ');
  const above = !!marked && <Text style={s.error} accessibilityRole="alert">{t('staff.check_above', { what: marked })}</Text>;

  return (
    <ManagePage back="/sites">
      <Title title={t('sites.new')} />
      <Input label={t('sites.name')} value={name} onChangeText={setName} error={errors.name} autoCapitalize="words" />
      {!place.shown ? (
        <>
          <Button label={t('sites.here')} onPress={place.here} loading={place.busy === 'here'} />
          <Quiet>{t('sites.or_address')}</Quiet>
          <Input label={t('sites.line')} value={line} onChangeText={setLine} onSubmitEditing={() => place.lookUp(line)} returnKeyType="search" />
          <Button variant="secondary" label={t('sites.search')} onPress={() => place.lookUp(line)} loading={place.busy === 'line'} disabled={!line.trim()} />
          {problem}
          {above}
          {!!place.problem && <Button variant="ghost" label={t('sites.details')} onPress={() => { place.byHand(line); setOpen({ address: true }); }} />}
        </>
      ) : (
        <>
          <WhereSummary
            onChange={toggle}
            lines={[
              { key: 'address', name: t('sites.address_label'), value: written || t('sites.no_address') },
              { key: 'distance', name: t('sites.distance_label'), value: distance === 'other' ? t('sites.other_value', { meters: other || '?' }) : distanceName(distance) },
              { key: 'time', name: t('sites.time_label'), value: t('sites.time_there', { place: placeName(place.zone, locale), time: timeThere(place.zone, locale) }) },
            ]}
          />
          {place.accuracy !== null && <Quiet>{t('sites.accuracy', { meters: place.accuracy })}</Quiet>}
          {!!place.zoneDoubt && (
            <Panel><Fact bad>{t('sites.check_time', { place: placeName(place.zoneDoubt, locale) })}</Fact></Panel>
          )}
          {!!place.typedPlace && (
            <Panel>
              <Fact bad={!place.typedPlace.text}>{place.typedPlace.text ? t('sites.point_at', { place: place.typedPlace.text }) : t('sites.point_unknown')}</Fact>
              {place.typedPlace.mismatch && <Fact bad>{t('sites.point_elsewhere')}</Fact>}
              {place.typedPlace.noNumber && <Fact bad>{t('sites.no_number')}</Fact>}
            </Panel>
          )}
          {open.address && (
            <>
              {field('address', t('sites.address'), errors.address)}
              {field('city', t('sites.city'))}
              {field('state', t('sites.state'))}
              {field('zipCode', t('sites.zip'))}
              {field('country', t('sites.country'))}
              <Input label={t('sites.position')} value={place.position} onChangeText={place.setPosition} onBlur={() => place.check(meters)} error={errors.position}
                keyboardType={Platform.OS === 'ios' ? 'numbers-and-punctuation' : 'phone-pad'} />
              <Button variant="ghost" label={t('sites.again')} onPress={() => { place.startOver(); setOpen({}); }} />
            </>
          )}
          {open.distance && (
            <>
              <Choices label={t('sites.distance_label')} chosen={[distance]} onPress={setDistance}
                options={(['building', 'block', 'yard', 'other'] as const).map((key) => ({ value: key, label: distanceName(key) }))} />
              {distance === 'other' && <Input label={t('sites.meters')} value={other} onChangeText={setOther} error={errors.radius} keyboardType="number-pad" />}
            </>
          )}
          {open.time && (
            <>
              {!!errors.time && <Text style={s.error} accessibilityRole="alert">{errors.time}</Text>}
              <Input label={t('sites.find_city')} value={city} onChangeText={setCity} autoCorrect={false} />
              {searchZones(city, locale).length ? (
                <Rows>
                  {searchZones(city, locale).map((zone) => (
                    <Row key={zone} title={placeName(zone, locale)} value={timeThere(zone, locale)} done={sameZone(zone, place.zone)}
                      onPress={() => { place.setZone(zone); setCity(''); toggle('time'); }} />
                  ))}
                </Rows>
              ) : <Quiet>{t('sites.no_city')}</Quiet>}
            </>
          )}
          <View style={s.switch}>
            <Text style={s.switchText}>{t('sites.require_tag')}</Text>
            <Switch value={requireNfc} onValueChange={setRequireNfc} accessibilityLabel={t('sites.require_tag')} />
          </View>
          {above}
          {!!errors.form && <Text style={s.error} accessibilityRole="alert">{errors.form}</Text>}
          <Button label={t('sites.add')} onPress={save} loading={busy} />
          <Quiet>{t('sites.next_tag')}</Quiet>
        </>
      )}
    </ManagePage>
  );
}

const s = StyleSheet.create({
  switch: { flexDirection: 'row', alignItems: 'center', gap: 12, minHeight: 48 },
  switchText: { flex: 1, fontSize: 16, color: colors.text },
  error: { fontSize: 15, color: colors.danger },
});
