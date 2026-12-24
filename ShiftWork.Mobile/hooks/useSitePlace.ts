import { useState } from 'react';
import * as Location from 'expo-location';
import { useTranslation } from '@/i18n';
import { phoneTimeZone, sameClock, zoneOf } from '@/utils/place';

const EMPTY = { address: '', city: '', state: '', zipCode: '', country: '' };
export type Address = typeof EMPTY;
type Point = { latitude: number; longitude: number };

/** A fix worse than this can put the site in the next block, and people there couldn't clock in. */
const GOOD_ENOUGH_METERS = 50;
const WAIT_MS = 15_000;

const inTime = <T,>(work: Promise<T>) => {
  let timer: ReturnType<typeof setTimeout>;
  return Promise.race([work, new Promise<never>((_, reject) => { timer = setTimeout(() => reject(new Error('timeout')), WAIT_MS); })])
    .finally(() => clearTimeout(timer));
};

const allowed = async () => (await Location.requestForegroundPermissionsAsync()).status === 'granted';

export type Fix =
  | { coords: Point; metersOff: number | null }
  | { problem: 'no_permission' | 'no_position' }
  | { problem: 'coarse'; meters: number };

/** Where this phone is, when that is good enough to be a site's point. */
export async function phoneFix(): Promise<Fix> {
  try {
    if (!(await allowed())) return { problem: 'no_permission' };
    const { coords } = await inTime(Location.getCurrentPositionAsync({ accuracy: Location.Accuracy.High }));
    const off = coords.accuracy == null ? null : Math.round(coords.accuracy);
    if (off !== null && off > GOOD_ENOUGH_METERS) return { problem: 'coarse', meters: off };
    return { coords: { latitude: +coords.latitude.toFixed(6), longitude: +coords.longitude.toFixed(6) }, metersOff: off };
  } catch {
    return { problem: 'no_position' };
  }
}

/** Where a new site is: from the phone, or from one line that is looked up. Without either it is saved with no point. */
export function useSitePlace() {
  const { t } = useTranslation();
  const [address, setAddress] = useState<Address>(EMPTY);
  const [point, setPoint] = useState<Point | null>(null);
  const [chosenZone, setZone] = useState<string | null>(null);
  const [shown, setShown] = useState(false);
  const [busy, setBusy] = useState<'here' | 'line' | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const [accuracy, setAccuracy] = useState<number | null>(null);
  const [typedPlace, setTypedPlace] = useState<{ text: string; noNumber?: boolean } | null>(null);
  // The zone of the point, when the phone's was kept instead and the person should look.
  const [zoneDoubt, setZoneDoubt] = useState<string | null>(null);

  /** The street is a convenience: without signal the position is still good. */
  const read = async (coords: Point) => {
    const [found] = await Location.reverseGeocodeAsync(coords).catch(() => []);
    return {
      numbered: !!found?.streetNumber,
      street: [found?.streetNumber, found?.street].filter(Boolean).join(' '),
      city: found?.city ?? '', state: found?.region ?? '', zipCode: found?.postalCode ?? '', country: found?.country ?? '',
    };
  };
  const forget = () => {
    setTypedPlace(null);
    setAccuracy(null);
    setZoneDoubt(null);
    setZone(null);
  };
  const take = (coords: Point, found: Address, metersOff: number | null) => {
    forget();
    setPoint({ latitude: +coords.latitude.toFixed(6), longitude: +coords.longitude.toFixed(6) });
    setAddress(found);
    setAccuracy(metersOff);
    setShown(true);
  };

  const here = async () => {
    setBusy('here');
    setProblem(null);
    const fix = await phoneFix();
    if ('problem' in fix) {
      setProblem(fix.problem === 'coarse' ? t('sites.coarse', { meters: fix.meters }) : t(`sites.${fix.problem}`));
    } else {
      const { street, numbered: _, ...rest } = await read(fix.coords);
      take(fix.coords, { address: street, ...rest }, fix.metersOff);
      // Next to a border the lookup can give the other side's zone, and the phone is standing right there.
      const found = zoneOf(fix.coords);
      const phone = phoneTimeZone();
      if (!sameClock(found, phone)) {
        setZone(phone);
        setZoneDoubt(found);
      }
    }
    setBusy(null);
  };

  const lookUp = async (line: string) => {
    if (!line.trim()) return;
    setBusy('line');
    setProblem(null);
    try {
      // Android looks addresses up only with the location permission; iOS doesn't ask for it.
      const granted = await allowed().catch(() => false);
      const results = await inTime(Location.geocodeAsync(line.trim())).catch(() => null);
      const coords = results?.[0];
      if (!coords) {
        setProblem(t(results ? 'sites.not_found' : granted ? 'sites.search_failed' : 'sites.search_no_permission'));
      } else {
        const { street, numbered, ...rest } = await read(coords);
        take(coords, { address: line.split(',')[0].trim(), ...rest }, null);
        const text = [street, rest.city, rest.state].filter(Boolean).join(', ');
        setTypedPlace({ text, noNumber: !!text && !numbered });
      }
    } catch {
      setProblem(t('sites.search_failed'));
    }
    setBusy(null);
  };

  return {
    address, setAddress, point, shown, busy, problem, here, lookUp, accuracy, typedPlace,
    zone: chosenZone ?? (point ? zoneOf(point) : phoneTimeZone()),
    setZone: (zone: string) => { setZoneDoubt(null); setZone(zone); },
    zoneDoubt,
    withoutPoint: (line: string) => { forget(); setAddress({ ...EMPTY, address: line.trim() }); setPoint(null); setProblem(null); setShown(true); },
    startOver: () => { forget(); setAddress(EMPTY); setPoint(null); setProblem(null); setShown(false); },
  };
}
