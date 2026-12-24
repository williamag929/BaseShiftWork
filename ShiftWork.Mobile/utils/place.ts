import { clockOf } from '@/utils/date.utils';
import tzlookup from '@photostructure/tz-lookup';
import { ZONES } from './zones';

type Point = { latitude: number; longitude: number };

export const phoneTimeZone = () => Intl.DateTimeFormat().resolvedOptions().timeZone || 'America/New_York';
export const zoneOf = (point: Point): string => tzlookup(point.latitude, point.longitude);

// The list of zones still has names that the lookup by position no longer gives.
const RENAMED: Record<string, string> = {
  'Africa/Asmera': 'Africa/Asmara', 'America/Buenos_Aires': 'America/Argentina/Buenos_Aires', 'America/Catamarca': 'America/Argentina/Catamarca',
  'America/Cordoba': 'America/Argentina/Cordoba', 'America/Jujuy': 'America/Argentina/Jujuy', 'America/Mendoza': 'America/Argentina/Mendoza',
  'America/Coral_Harbour': 'America/Atikokan', 'America/Godthab': 'America/Nuuk', 'America/Indianapolis': 'America/Indiana/Indianapolis',
  'America/Louisville': 'America/Kentucky/Louisville', 'Asia/Calcutta': 'Asia/Kolkata', 'Asia/Katmandu': 'Asia/Kathmandu', 'Asia/Rangoon': 'Asia/Yangon',
  'Asia/Saigon': 'Asia/Ho_Chi_Minh', 'Atlantic/Faeroe': 'Atlantic/Faroe', 'Europe/Kiev': 'Europe/Kyiv', 'Pacific/Ponape': 'Pacific/Pohnpei',
  'Pacific/Truk': 'Pacific/Chuuk',
};
export const sameZone = (a: string, b: string) => (RENAMED[a] ?? a) === (RENAMED[b] ?? b);

export function sameClock(a: string, b: string, now: Date = new Date()): boolean {
  try {
    const [first, second] = [a, b].map((timeZone) =>
      new Intl.DateTimeFormat('en-US', { day: 'numeric', hour: 'numeric', minute: '2-digit', timeZone }).format(now));
    return first === second;
  } catch {
    return true;
  }
}

const SPANISH: Record<string, string> = {
  New_York: 'Nueva York', Los_Angeles: 'Los Ángeles', Bogota: 'Bogotá', Mexico_City: 'Ciudad de México', Havana: 'La Habana',
  Panama: 'Panamá', Cancun: 'Cancún', Merida: 'Mérida', Asuncion: 'Asunción', Sao_Paulo: 'São Paulo', Santo_Domingo: 'Santo Domingo',
  London: 'Londres', Lisbon: 'Lisboa', Paris: 'París', Rome: 'Roma', Berlin: 'Berlín', Brussels: 'Bruselas',
};

/** Where Loqzen is used, so these are offered before anything is typed, and found by their country too. */
const COMMON: Record<string, string> = {
  'America/Bogota': 'colombia cali medellin barranquilla', 'America/New_York': 'estados unidos usa eastern este miami',
  'America/Chicago': 'estados unidos usa central houston dallas',
  'America/Denver': 'estados unidos usa mountain', 'America/Phoenix': 'estados unidos usa arizona', 'America/Los_Angeles': 'estados unidos usa pacific pacifico',
  'America/Anchorage': 'estados unidos usa alaska', 'Pacific/Honolulu': 'estados unidos usa hawaii', 'America/Puerto_Rico': 'puerto rico',
};

export function placeName(zone: string, locale: string): string {
  const city = zone.slice(zone.lastIndexOf('/') + 1);
  return (locale === 'es' && SPANISH[city]) || city.replace(/_/g, ' ');
}

export function timeThere(zone: string, locale: string, now: Date = new Date()): string {
  try {
    const [hour, minute] = new Intl.DateTimeFormat('en-US', { hour: '2-digit', minute: '2-digit', hourCycle: 'h23', timeZone: zone }).format(now).split(':').map(Number);
    return clockOf(hour, minute, locale).text;
  } catch {
    return '';
  }
}

const plain = (text: string) => text.toLowerCase().normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/_/g, ' ').trim();

export function searchZones(query: string, locale: string): string[] {
  const wanted = plain(query);
  if (!wanted) return Object.keys(COMMON);
  return ZONES.filter((zone) => plain(`${zone} ${placeName(zone, locale)} ${COMMON[zone] ?? ''}`).includes(wanted)).slice(0, 15);
}

/** Distance on the ground between two points, close enough for telling a block from a town. */
export function metersBetween(a: { latitude: number; longitude: number }, b: { latitude: number; longitude: number }): number {
  const rad = Math.PI / 180;
  const x = (b.longitude - a.longitude) * rad * Math.cos(((a.latitude + b.latitude) / 2) * rad);
  const y = (b.latitude - a.latitude) * rad;
  return Math.hypot(x, y) * 6_371_000;
}
