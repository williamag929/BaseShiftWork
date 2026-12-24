/**
 * Format date to ISO string for API
 */
export const formatDateForApi = (date: Date): string => {
  return date.toISOString();
};

/** The calendar day where the phone is, as YYYY-MM-DD. toISOString() gives tomorrow in the evening. */
export const localDay = (date: Date = new Date()): string => {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
};

// Active display locale for date/time formatting. Set by the i18n LocaleProvider
// whenever the app language changes; API-bound formatting is unaffected.
let displayLocale = 'en-US';

export const setDateLocale = (locale: 'en' | 'es'): void => {
  displayLocale = locale === 'es' ? 'es' : 'en-US';
};

export const getDateLocale = (): string => displayLocale;

/**
 * Format date for display
 */
export const formatDate = (date: Date | string): string => {
  const d = typeof date === 'string' ? new Date(date) : date;
  return d.toLocaleDateString(displayLocale, {
    month: 'short',
    day: 'numeric',
    year: 'numeric',
  });
};

/** "lun 11 ene": how people name a day that is near. The year appears only when it is another one. */
export const formatDay = (date: Date): string =>
  date.toLocaleDateString(displayLocale, {
    weekday: 'short', day: 'numeric', month: 'short', ...(date.getFullYear() === new Date().getFullYear() ? {} : { year: 'numeric' }),
  }).replace(',', '');

export const formatWeekday = (date: Date | string): string =>
  new Date(date).toLocaleDateString(displayLocale, { weekday: 'short' }).replace('.', '');

// Not to break inside a time, so that "a. m." never falls onto a line of its own.
const SPACE = '\u00a0';

/**
 * A 12-hour time, written here rather than by the engine: phones disagree on "a. m.", and some write
 * the 24-hour clock in Spanish or 0:00 at noon.
 */
export const clockOf = (hour: number, minute: number, locale: string = displayLocale) => {
  const face = `${hour % 12 || 12}:${String(minute).padStart(2, '0')}`;
  const half = locale.startsWith('es') ? `${hour < 12 ? 'a' : 'p'}.${SPACE}m.` : hour < 12 ? 'AM' : 'PM';
  return { face, half, text: `${face}${SPACE}${half}` };
};

type Clock = ReturnType<typeof clockOf>;

/** The half of the day is written once when both ends share it. */
const between = (start: Clock, end: Clock, sameDay: boolean) =>
  `${sameDay && start.half === end.half ? start.face : start.text}${displayLocale === 'es' ? ' a ' : ' – '}${end.text}`;

/** Two wall times, HH:mm. An end that is not after its start is on the next day. */
export const formatTimeRange = (start: string, end: string): string => {
  const of = (hm: string) => clockOf(Number(hm.slice(0, 2)), Number(hm.slice(3, 5)));
  return between(of(start), of(end), end > start);
};

/**
 * Format time for display (local timezone — use for real UTC instants like clock-in/out)
 */
export const formatTime = (date: Date | string): string => {
  const d = typeof date === 'string' ? new Date(date) : date;
  return clockOf(d.getHours(), d.getMinutes()).text;
};

/**
 * Returns the short timezone abbreviation for an IANA ID (e.g. "EST", "JST").
 * Returns '' for unknown or invalid IDs.
 */
export const getTimeZoneLabel = (ianaId: string): string => {
  try {
    const parts = Intl.DateTimeFormat('en-US', {
      timeZone: ianaId,
      timeZoneName: 'short',
    }).formatToParts(new Date());
    return parts.find(p => p.type === 'timeZoneName')?.value ?? '';
  } catch {
    return '';
  }
};

/**
 * Format schedule time for display (reads UTC hours as wall-clock time).
 * Schedule times are stored as UTC where the UTC value IS the intended local time.
 * Use this for ScheduleShift.startDate / endDate.
 * Optionally pass the company's IANA timezone ID to append the timezone abbreviation (e.g. "9:00 AM EST").
 */
export const formatScheduleTime = (date: Date | string, timeZoneId?: string): string => {
  const d = typeof date === 'string' ? new Date(date) : date;
  const formatted = formatTime(new Date(2000, 0, 1, d.getUTCHours(), d.getUTCMinutes()));
  if (timeZoneId) {
    const label = getTimeZoneLabel(timeZoneId);
    return label ? `${formatted} ${label}` : formatted;
  }
  return formatted;
};

/** The start and end of a shift: UTC hours are the wall clock, as in formatScheduleTime. */
export const formatScheduleRange = (start: Date | string, end: Date | string, timeZoneId?: string): string => {
  const [from, to] = [new Date(start), new Date(end)];
  const of = (d: Date) => clockOf(d.getUTCHours(), d.getUTCMinutes());
  const range = between(of(from), of(to), from.toISOString().slice(0, 10) === to.toISOString().slice(0, 10));
  const label = timeZoneId ? getTimeZoneLabel(timeZoneId) : '';
  return label ? `${range} ${label}` : range;
};

/**
 * Format date and time for display
 */
export const formatDateTime = (date: Date | string): string => {
  return `${formatDate(date)} ${formatTime(date)}`;
};

/**
 * Get start of day
 */
export const getStartOfDay = (date: Date): Date => {
  const d = new Date(date);
  d.setHours(0, 0, 0, 0);
  return d;
};

/**
 * Get end of day
 */
export const getEndOfDay = (date: Date): Date => {
  const d = new Date(date);
  d.setHours(23, 59, 59, 999);
  return d;
};

/**
 * Get start of week (Sunday)
 */
export const getStartOfWeek = (date: Date): Date => {
  const d = new Date(date);
  const day = d.getDay();
  const diff = d.getDate() - day;
  return getStartOfDay(new Date(d.setDate(diff)));
};

/**
 * Get end of week (Saturday)
 */
export const getEndOfWeek = (date: Date): Date => {
  const startOfWeek = getStartOfWeek(date);
  const endOfWeek = new Date(startOfWeek);
  endOfWeek.setDate(startOfWeek.getDate() + 6);
  return getEndOfDay(endOfWeek);
};

/**
 * Get start of day in UTC
 */
export const getStartOfDayUTC = (date: Date): Date => {
  return new Date(Date.UTC(date.getUTCFullYear(), date.getUTCMonth(), date.getUTCDate()));
};

/**
 * Get end of day in UTC
 */
export const getEndOfDayUTC = (date: Date): Date => {
  return new Date(Date.UTC(date.getUTCFullYear(), date.getUTCMonth(), date.getUTCDate(), 23, 59, 59, 999));
};

/**
 * Get start of week (Sunday) in UTC
 */
export const getStartOfWeekUTC = (date: Date): Date => {
  const day = date.getUTCDay();
  return new Date(Date.UTC(date.getUTCFullYear(), date.getUTCMonth(), date.getUTCDate() - day));
};

/**
 * Get end of week (Saturday) in UTC
 */
export const getEndOfWeekUTC = (date: Date): Date => {
  const startOfWeekUtc = getStartOfWeekUTC(date);
  return new Date(Date.UTC(
    startOfWeekUtc.getUTCFullYear(),
    startOfWeekUtc.getUTCMonth(),
    startOfWeekUtc.getUTCDate() + 6,
    23,
    59,
    59,
    999
  ));
};

/**
 * Get start of month
 */
export const getStartOfMonth = (date: Date): Date => {
  const d = new Date(date.getFullYear(), date.getMonth(), 1);
  return getStartOfDay(d);
};

/**
 * Get end of month
 */
export const getEndOfMonth = (date: Date): Date => {
  const d = new Date(date.getFullYear(), date.getMonth() + 1, 0);
  return getEndOfDay(d);
};

/**
 * Calculate duration between two dates in hours
 */
export const calculateDuration = (start: Date | string, end: Date | string): number => {
  const startDate = typeof start === 'string' ? new Date(start) : start;
  const endDate = typeof end === 'string' ? new Date(end) : end;
  const diff = endDate.getTime() - startDate.getTime();
  return Math.round((diff / (1000 * 60 * 60)) * 100) / 100; // Hours with 2 decimal places
};

/**
 * Format duration in hours to readable string
 */
export const formatDuration = (hours: number): string => {
  const h = Math.floor(hours);
  const m = Math.round((hours - h) * 60);
  return m > 0 ? `${h}h ${m}m` : `${h}h`;
};
