import type { TimeOffType } from './schemas/timeoff';

export type Asked =
  | { kind: 'time_off'; type: TimeOffType; start: Date; end: Date }
  | { kind: 'time_off_no_day' }
  | { kind: 'hours' }
  | { kind: 'schedule' }
  | { kind: 'add_person'; name: string; email: string; phone: string }
  | { kind: 'add_site'; name: string }
  | { kind: 'unknown' };

const WEEKDAYS: Record<string, number> = {
  domingo: 0, lunes: 1, martes: 2, miercoles: 3, jueves: 4, viernes: 5, sabado: 6,
  sunday: 0, monday: 1, tuesday: 2, wednesday: 3, thursday: 4, friday: 5, saturday: 6,
};
const MONTHS = [
  ['enero', 'january'], ['febrero', 'february'], ['marzo', 'march'], ['abril', 'april'], ['mayo', 'may'], ['junio', 'june'],
  ['julio', 'july'], ['agosto', 'august'], ['septiembre', 'september'], ['octubre', 'october'], ['noviembre', 'november'], ['diciembre', 'december'],
];
const MONTH = MONTHS.flat().join('|');
const monthOf = (name: string) => MONTHS.findIndex((m) => m.includes(name));

const plain = (text: string) => text.toLowerCase().normalize('NFD').replace(/[\u0300-\u036f]/g, '');
const addDays = (d: Date, n: number) => new Date(d.getFullYear(), d.getMonth(), d.getDate() + n);

/** The next time that date comes; null when the calendar has no such day. */
const nextDate = (day: number, month: number, today: Date): Date | null => {
  for (const year of [today.getFullYear(), today.getFullYear() + 1]) {
    const date = new Date(year, month, day);
    if (date.getMonth() === month && date >= today) return date;
  }
  return null;
};

function daysIn(said: string, today: Date): Date[] {
  // "el lunes en la mañana" is Monday; the same word alone is tomorrow.
  const text = said.replace(/\b(la|cada|esta) manana\b/g, '$1');
  const found: { at: number; date: Date | null }[] = [];
  const take = (pattern: RegExp, read: (m: RegExpExecArray) => (Date | null)[]) => {
    for (const m of text.matchAll(pattern)) read(m as RegExpExecArray).forEach((date, i) => found.push({ at: m.index! + i, date }));
  };
  // "del 18 al 22 de enero" and "january 18 to 22" name the month once
  const pairEs = new RegExp(`(\\d{1,2}) (?:al|a|y) (\\d{1,2}) de (${MONTH})`, 'g');
  const pairEn = new RegExp(`(${MONTH}) (\\d{1,2})(?:st|nd|rd|th)? (?:to|-|and) (\\d{1,2})\\b`, 'g');
  take(pairEs, (m) => [nextDate(+m[1], monthOf(m[3]), today), nextDate(+m[2], monthOf(m[3]), today)]);
  take(pairEn, (m) => [nextDate(+m[2], monthOf(m[1]), today), nextDate(+m[3], monthOf(m[1]), today)]);
  if (!found.length) {
    take(new RegExp(`(\\d{1,2}) de (${MONTH})`, 'g'), (m) => [nextDate(+m[1], monthOf(m[2]), today)]);
    take(new RegExp(`(${MONTH}) (\\d{1,2})`, 'g'), (m) => [nextDate(+m[2], monthOf(m[1]), today)]);
    take(/\b(hoy|today|pasado manana|day after tomorrow|manana|tomorrow)\b/g, (m) =>
      [addDays(today, { hoy: 0, today: 0, 'pasado manana': 2, 'day after tomorrow': 2 }[m[1]] ?? 1)]);
    take(new RegExp(`\\b(${Object.keys(WEEKDAYS).join('|')})\\b`, 'g'), (m) =>
      [addDays(today, ((WEEKDAYS[m[1]] - today.getDay() + 6) % 7) + 1)]);
  }
  if (found.some((f) => !f.date)) return [];
  return found.sort((a, b) => a.at - b.at).map((f) => f.date!);
}

const ADD = 'agrega(?:r)?|anade|anadir|add|registra(?:r)?|crea(?:r)?|create';
const NEW = 'nuevo|nueva|new';
const WORKER = 'persona|empleado|empleada|trabajador|trabajadora|person|employee|worker';
const ADD_SITE = new RegExp(`\\b(?:(?:${ADD}) (?:(?:un|una|el|la|a|an|the) )?(?:(?:${NEW}) )?|(?:${NEW}) )(?:sitio|obra|job ?site|site)\\b`);
const ADD_PERSON = new RegExp(`\\b(?:${ADD}|invita(?:r)?|invite)\\b|\\b(?:${NEW}) (?:${WORKER})\\b`);
const EMAIL = /[^\s@,;]+@[^\s@,;]+\.[a-z]{2,}/i;
const PHONE = /\+?\d[\d\s().-]{5,}\d/;
const FILLER = new RegExp(`^(?:\\s*(?:a|al|an|un|una|the|${NEW}|${WORKER}|llamad[oa]|called|named)(?![\\p{L}]))+`, 'iu');
const tidy = (text: string) => text.replace(FILLER, '').replace(/^[\s:,-]+|[\s:,.-]+$/g, '').replace(/\s+/g, ' ');

/** Who to add, from the words after the verb. It only fills the form in, where the manager reads it. */
function person(said: string, rest: string): Asked {
  const email = EMAIL.exec(said)?.[0] ?? '';
  const without = rest.replace(EMAIL, ' ');
  const phone = PHONE.exec(without)?.[0] ?? '';
  const name = tidy(without.replace(PHONE, ' ').replace(/(?<![\p{L}])(con|with|correo|email|telefono|teléfono|phone)(?![\p{L}]).*$/iu, ''));
  return { kind: 'add_person', name, email, phone };
}

/**
 * What a person wants, from their own words in English or Spanish. It runs on the phone, so it works without signal,
 * and it never fills in a day that wasn't said: a wrong request would reach the manager.
 */
export function understand(words: string, now: Date = new Date()): Asked {
  // Composed, so a position found in the plain text is the same one in the original.
  const text = words.normalize('NFC');
  const said = plain(text);
  const site = ADD_SITE.exec(said);
  if (site) return { kind: 'add_site', name: tidy(text.slice(site.index + site[0].length)) };
  const today = new Date(now.getFullYear(), now.getMonth(), now.getDate());
  const sick = /\b(enferm\w*|sick|ill|medico|doctor)\b/.test(said);
  const vacation = /\b(vacacion\w*|vacation|holiday)\b/.test(said);
  if (sick || vacation || /\b(libres?|off|no puedo ir|no puedo trabajar|can'?t (?:work|come|go)|permiso|pto)\b/.test(said)) {
    const days = daysIn(said, today);
    if (!days.length) return { kind: 'time_off_no_day' };
    const start = days[0];
    let end = days[days.length - 1];
    if (end < start) end = addDays(end, 7);
    if (end < start) return { kind: 'time_off_no_day' };
    return { kind: 'time_off', type: sick ? 'Sick' : vacation ? 'Vacation' : 'PTO', start, end };
  }
  if (/\b(horas|hours)\b/.test(said)) return { kind: 'hours' };
  if (/\b(horario|turnos?|schedule|shifts?|donde trabajo|cuando trabajo|where do i work|when do i work)\b/.test(said)) return { kind: 'schedule' };
  const add = ADD_PERSON.exec(said);
  if (add) return person(text, text.slice(add.index + add[0].length));
  return { kind: 'unknown' };
}
