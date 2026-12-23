const digits = (phone?: string | null) => (phone ?? '').replace(/\D/g, '');
const lower = (text?: string | null) => (text ?? '').trim().toLowerCase();

export const isEmail = (text: string) => /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(text.trim());

/** Same rule as the server: the last ten digits, so a country code doesn't hide a repeat. */
const phoneKey = (phone?: string | null) => (digits(phone).length < 7 ? '' : digits(phone).slice(-10));

export function sameContact(people: { email?: string | null; phoneNumber?: string | null }[], email: string, phone: string): 'email' | 'phone' | null {
  if (lower(email) && people.some((p) => lower(p.email) === lower(email))) return 'email';
  if (phoneKey(phone) && people.some((p) => phoneKey(p.phoneNumber) === phoneKey(phone))) return 'phone';
  return null;
}

export const siteNameTaken = (sites: { name: string }[], name: string) => sites.some((s) => lower(s.name) === lower(name));

export function parsePosition(text: string): { latitude: number; longitude: number } | null {
  const found = /^\s*(-?\d+(?:\.\d+)?)\s*[,;\s]\s*(-?\d+(?:\.\d+)?)\s*$/.exec(text);
  if (!found) return null;
  const latitude = Number(found[1]);
  const longitude = Number(found[2]);
  // 0, 0 is what an empty form sends; no job site is there.
  if (Math.abs(latitude) > 90 || Math.abs(longitude) > 180 || (!latitude && !longitude)) return null;
  return { latitude, longitude };
}

const ZONES = ['America/New_York', 'America/Chicago', 'America/Denver', 'America/Phoenix', 'America/Los_Angeles', 'America/Anchorage', 'Pacific/Honolulu', 'America/Puerto_Rico'];

export const phoneTimeZone = () => Intl.DateTimeFormat().resolvedOptions().timeZone || ZONES[0];
/** The phone's own zone first: a site is nearly always where the manager is. */
export const timeZoneChoices = () => [...new Set([phoneTimeZone(), ...ZONES])];
