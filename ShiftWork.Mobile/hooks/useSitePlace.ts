import { useRef, useState } from 'react';
import * as Location from 'expo-location';
import { useTranslation } from '@/i18n';
import { metersBetween, phoneTimeZone, zoneOf } from '@/utils/place';
import { parsePosition } from '@/utils/peopleSites';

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

/** Where a new site is: from the phone, from one line that is looked up, or typed when neither works. */
export function useSitePlace() {
  const { t } = useTranslation();
  const [address, setAddress] = useState<Address>(EMPTY);
  const [position, setPositionText] = useState('');
  const [chosenZone, setZone] = useState<string | null>(null);
  const [shown, setShown] = useState(false);
  const [busy, setBusy] = useState<'here' | 'line' | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const [accuracy, setAccuracy] = useState<number | null>(null);
  const [typedPlace, setTypedPlace] = useState<{ text: string; mismatch: boolean } | null>(null);
  // The typed position that still has to be shown as a place before it is saved.
  const unchecked = useRef<string | null>(null);
  const point = parsePosition(position);

  const allowed = async () => (await Location.requestForegroundPermissionsAsync()).status === 'granted';
  /** The street is a convenience: without signal the position is still good. */
  const read = async (coords: Point) => {
    const [found] = await Location.reverseGeocodeAsync(coords).catch(() => []);
    return {
      street: [found?.streetNumber, found?.street].filter(Boolean).join(' '),
      city: found?.city ?? '', state: found?.region ?? '', zipCode: found?.postalCode ?? '', country: found?.country ?? '',
    };
  };
  const forget = () => { unchecked.current = null; setTypedPlace(null); setAccuracy(null); };
  const take = (coords: Point, found: Address, metersOff: number | null) => {
    forget();
    setPositionText(`${+coords.latitude.toFixed(6)}, ${+coords.longitude.toFixed(6)}`);
    setAddress(found);
    setAccuracy(metersOff);
    setZone(null);
    setShown(true);
  };

  const here = async () => {
    setBusy('here');
    setProblem(null);
    try {
      if (!(await allowed())) {
        setProblem(t('sites.no_permission'));
      } else {
        const { coords } = await inTime(Location.getCurrentPositionAsync({ accuracy: Location.Accuracy.High }));
        const off = coords.accuracy == null ? null : Math.round(coords.accuracy);
        if (off !== null && off > GOOD_ENOUGH_METERS) {
          setProblem(t('sites.coarse', { meters: off }));
        } else {
          const { street, ...rest } = await read(coords);
          take(coords, { address: street, ...rest }, off);
        }
      }
    } catch {
      setProblem(t('sites.no_position'));
    }
    setBusy(null);
  };

  const lookUp = async (line: string) => {
    if (!line.trim()) return;
    setBusy('line');
    setProblem(null);
    try {
      // Android looks addresses up only with the location permission; iOS doesn't ask for it.
      await allowed().catch(() => false);
      const [coords] = await Location.geocodeAsync(line.trim());
      if (!coords) throw new Error('not found');
      const { street: _, ...rest } = await read(coords);
      take(coords, { address: line.split(',')[0].trim(), ...rest }, null);
    } catch {
      setProblem(t('sites.not_found'));
    }
    setBusy(null);
  };

  /** Says where a typed position is, and whether that is far from the written address. */
  const check = async (meters: number) => {
    const typed = unchecked.current;
    const at = typed === null ? null : parsePosition(typed);
    if (!at) return;
    unchecked.current = null;
    const found = await read(at);
    const written = [address.address, address.city, address.state].filter(Boolean).join(', ');
    const [there] = written ? await Location.geocodeAsync(written).catch(() => []) : [];
    setTypedPlace({
      text: [found.street, found.city, found.state].filter(Boolean).join(', '),
      mismatch: !!there && metersBetween(at, there) > Math.max(300, meters || 0),
    });
  };

  return {
    address, setAddress, position, point, shown, busy, problem, here, lookUp, accuracy, typedPlace, check,
    setPosition: (text: string) => {
      forget();
      unchecked.current = text;
      setPositionText(text);
    },
    needsCheck: () => unchecked.current !== null && !!parsePosition(unchecked.current),
    zone: chosenZone ?? (point ? zoneOf(point) : phoneTimeZone()),
    setZone,
    byHand: (line: string) => { forget(); setAddress({ ...EMPTY, address: line.trim() }); setPositionText(''); setZone(null); setProblem(null); setShown(true); },
    startOver: () => { forget(); setAddress(EMPTY); setPositionText(''); setZone(null); setProblem(null); setShown(false); },
  };
}
