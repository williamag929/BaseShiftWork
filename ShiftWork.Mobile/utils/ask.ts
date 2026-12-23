import type { TimeOffType } from './schemas/timeoff';

export type Asked =
  | { kind: 'time_off'; type: TimeOffType; start: Date; end: Date }
  | { kind: 'time_off_no_day' }
  | { kind: 'hours' }
  | { kind: 'schedule' }
  | { kind: 'add_person'; name: string; email: string; phone: string }
  | { kind: 'add_site'; name: string; address?: string }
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
const SITE = 'sitio|obra|job ?site|site';
const ADD_VERB = `(?:${ADD}|invita(?:r)?|invite)\\b`;
// After "add" or "registrar" these are the person's own things, not somebody to add.
const NOT_SOMEBODY = '(?!\\s*(?:(?:a|al|el|la|un|una|an|the|my|mi|mis|new|nuevo|nueva) )*(?:(?:vacacion\\w*|vacation|holidays?|sick|enferm\\w*|pto|permiso|time off|day off|dia libre|libre|off|hoy|today|manana|tomorrow|pasado|horas?|hours?|turnos?|shifts?|horario|schedule|salida|entrada|llegada|jornada|reporte|report|clock|punch|fichaje|marca)\\b|\\d+ ?(?:horas?|hours?|dias?|days?)\\b))';
// "a new site manager" is somebody, not a site.
const SITE_ROLE = 'manager|supervisor|lead|foreman|worker|engineer|admin\\w*';
const SITE_PHRASE = `(?:${ADD}) (?:(?:un|una|el|la|a|an|the) )?(?:(?:${NEW}) )?(?:${SITE})\\b(?!\\s+(?:${SITE_ROLE}))`;
const START = '^\\s*(?:(?:por favor|please),? )?';

const STARTS_SITE = new RegExp(`${START}(?:${SITE_PHRASE}|(?:${NEW}) (?:${SITE})\\b)`);
const STARTS_PERSON = new RegExp(`${START}(?:${ADD_VERB}${NOT_SOMEBODY}|(?:${NEW}) (?:${WORKER})\\b)`);
const ADD_SITE = new RegExp(`\\b${SITE_PHRASE}`);
const ADD_PERSON = new RegExp(`\\b${ADD_VERB}${NOT_SOMEBODY}`);
const EMAIL = /[^\s@,;<>()[\]]+@[^\s@,;<>()[\]]+\.[a-z]{2,}/gi;
const PHONE = /(?:\+\d{1,3}[\s.-]?\(|\+?\(|\+?)\d[\d\s().-]{5,}\d/g;
const EXTENSION = /(?<!\p{L})(?:ext\.?|extensi[oó]n)\s*\d+/giu;
const FILLER = new RegExp(`^(?:\\s*(?:a|al|an|un|una|the|${NEW}|(?:site|obra) (?:${SITE_ROLE})|${WORKER}|llamad[oa]|called|named)(?![\\p{L}]))+`, 'iu');
const tidy = (text: string) => text.replace(FILLER, '').replace(/^[\s:,-]+|[\s:,.-]+$/g, '').replace(/\s+/g, ' ');

// A wrong name is worse than an empty field: a list of people or the rest of a sentence is not a name.
const NOT_A_NAME = /(?<![\p{L}])(y|and|to|al|a la|sitio|site|obra|ext|que|who|para|for|por|en|on|at|in|como|as|hoy|today|mañana|tomorrow|desde|from|vacacion\w*|vacation|solicitud|request|permiso|pto|me|off|enferm\w*|sick)(?![\p{L}])|[,&/]/iu;
const nameIn = (text: string) => {
  const name = tidy(text);
  const words = name.split(' ');
  return NOT_A_NAME.test(name) || words.length > 5 || !words.every((w) => /^\p{L}[\p{L}'’.-]*$/u.test(w)) ? '' : name;
};

const PLACE_WORD = /^(?:calle|carrera|cra|cll|cl|kr|avenida|av|diagonal|transversal|street|road|avenue)\b/i;

/** The words after "a site": what it is called, and where it is when that was said too. */
function site(rest: string): Asked {
  const said = rest.replace(/^[\s:,-]+|[\s:,.-]+$/g, '');
  const at = /(^|\s)(?:en|at|in)\s+/i.exec(said);
  const after = at ? said.slice(at.index + at[0].length) : '';
  // "Parque en la Loma" is a name: in the middle, only what looks like a street is an address.
  if (at && (!tidy(said.slice(0, at.index)) || /\d/.test(after) || PLACE_WORD.test(after))) {
    return { kind: 'add_site', name: tidy(said.slice(0, at.index)), address: after };
  }
  return { kind: 'add_site', name: tidy(rest) };
}

/** Who to add, from the words after the verb. It only fills the form in, where the manager reads it. */
function person(said: string, rest: string): Asked {
  const emails = said.match(EMAIL) ?? [];
  const without = rest.replace(EMAIL, ' ').replace(/[<>()[\]]/g, (c) => (/\d\)|\(\d/.test(rest) ? c : ' '));
  const noExtension = without.replace(EXTENSION, ' ');
  const phones = noExtension.match(PHONE) ?? [];
  const sure = phones.length === 1 && noExtension === without;
  const name = nameIn(noExtension.replace(PHONE, ' ').replace(/(?<![\p{L}])(con|with|correo|email|telefono|teléfono|phone)(?![\p{L}]).*$/iu, ''));
  return { kind: 'add_person', name, email: emails.length === 1 ? emails[0] : '', phone: sure ? phones[0]! : '' };
}

/**
 * What a person wants, from their own words in English or Spanish. It runs on the phone, so it works without signal,
 * and it never fills in a day that wasn't said: a wrong request would reach the manager.
 */
export function understand(words: string, now: Date = new Date()): Asked {
  // Composed, so a position found in the plain text is the same one in the original.
  const text = words.normalize('NFC');
  const said = plain(text);
  const newSite = (m: RegExpExecArray) => site(text.slice(m.index + m[0].length));
  const newPerson = (m: RegExpExecArray) => person(text, text.slice(m.index + m[0].length));
  // A sentence that begins with the order is one. Elsewhere, time off, hours and shifts are looked for first.
  const firstSite = STARTS_SITE.exec(said);
  if (firstSite) return newSite(firstSite);
  const firstPerson = STARTS_PERSON.exec(said);
  if (firstPerson) {
    // "Crea una solicitud de vacaciones" starts the same way, but names nobody: it is read further down.
    const got = newPerson(firstPerson);
    if (got.kind === 'add_person' && (got.name || got.email || got.phone)) return got;
  }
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
  const anySite = ADD_SITE.exec(said);
  if (anySite) return newSite(anySite);
  const add = ADD_PERSON.exec(said);
  if (add) return newPerson(add);
  return { kind: 'unknown' };
}
