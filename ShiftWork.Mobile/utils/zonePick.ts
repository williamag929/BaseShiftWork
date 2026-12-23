import { ZONES } from './zones';

const SPANISH: Record<string, string> = {
  New_York: 'Nueva York', Los_Angeles: 'Los Ángeles', Bogota: 'Bogotá', Mexico_City: 'Ciudad de México', Havana: 'La Habana',
  Panama: 'Panamá', Cancun: 'Cancún', Merida: 'Mérida', Asuncion: 'Asunción', Sao_Paulo: 'São Paulo', Santo_Domingo: 'Santo Domingo',
  London: 'Londres', Lisbon: 'Lisboa', Paris: 'París', Rome: 'Roma', Berlin: 'Berlín', Brussels: 'Bruselas',
};

/** Where Loqzen is used, so these are offered before anything is typed, and found by their country too. */
const COMMON: Record<string, string> = {
  'America/Bogota': 'colombia cali medellin barranquilla', 'America/New_York': 'estados unidos usa eastern este miami',
  'America/Chicago': 'estados unidos usa central houston dallas', 'America/Denver': 'estados unidos usa mountain',
  'America/Phoenix': 'estados unidos usa arizona', 'America/Los_Angeles': 'estados unidos usa pacific pacifico',
  'America/Puerto_Rico': 'puerto rico', 'America/Mexico_City': 'mexico',
};

/** Null when the phone does not say: a company set to UTC would count every day wrong without anybody noticing. */
export function phoneZone(): string | null {
  const zone = Intl.DateTimeFormat().resolvedOptions().timeZone;
  return zone && zone !== 'Etc/Unknown' ? zone : null;
}

export function placeName(zone: string, locale: string): string {
  const city = zone.slice(zone.lastIndexOf('/') + 1);
  return (locale.startsWith('es') && SPANISH[city]) || city.replace(/_/g, ' ');
}

export function timeThere(zone: string, locale: string): string {
  try {
    return new Intl.DateTimeFormat(locale.startsWith('es') ? 'es-US' : 'en-US', { hour: 'numeric', minute: '2-digit', timeZone: zone }).format(new Date());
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
