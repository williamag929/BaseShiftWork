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

/**
 * Format time for display (local timezone — use for real UTC instants like clock-in/out)
 */
export const formatTime = (date: Date | string): string => {
  const d = typeof date === 'string' ? new Date(date) : date;
  return d.toLocaleTimeString(displayLocale, {
    hour: 'numeric',
    minute: '2-digit',
    hour12: true,
  });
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
  const hours = d.getUTCHours();
  const minutes = d.getUTCMinutes();
  const ampm = hours >= 12 ? 'PM' : 'AM';
  const displayHours = hours % 12 || 12;
  const displayMinutes = minutes.toString().padStart(2, '0');
  const formatted = `${displayHours}:${displayMinutes} ${ampm}`;
  if (timeZoneId) {
    const label = getTimeZoneLabel(timeZoneId);
    return label ? `${formatted} ${label}` : formatted;
  }
  return formatted;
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
