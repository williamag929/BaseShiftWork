const lower = (text?: string | null) => (text ?? '').trim().toLowerCase();

const EMAIL = /^[^\s@<>()[\]{},;:"\\]+@[^\s@<>()[\]{},;:"\\]+\.[A-Za-z]{2,}$/;
export const isEmail = (text: string) => {
  const email = text.trim();
  return EMAIL.test(email) && !email.includes('..') && !email.startsWith('.');
};

/** Same rule as the server: no extension, and no 1 in front of a United States number. */
const phoneKey = (phone?: string | null) => {
  let digits = (phone ?? '').replace(/\s*(?:ext\.?|extensi[oó]n|x|#)\s*\d+\s*$/i, '').replace(/\D/g, '');
  if (digits.length === 11 && digits.startsWith('1')) digits = digits.slice(1);
  return digits.length < 7 ? '' : digits;
};

export const emailOwner = <T extends { email?: string | null }>(people: T[], email: string): T | undefined =>
  lower(email) ? people.find((p) => lower(p.email) === lower(email)) : undefined;

/** Who already has this phone. Relatives share phones, so it is a warning and not a refusal. */
export const phoneOwner = <T extends { phoneNumber?: string | null }>(people: T[], phone: string): T | undefined =>
  phoneKey(phone) ? people.find((p) => phoneKey(p.phoneNumber) === phoneKey(phone)) : undefined;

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
