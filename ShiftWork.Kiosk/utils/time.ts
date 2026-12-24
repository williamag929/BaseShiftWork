/**
 * A 12-hour time, written here rather than by the engine: tablets disagree on "a. m.", and some write
 * the 24-hour clock in Spanish.
 */
export function clockTime(date: Date, locale: string): string {
  const hour = date.getHours();
  const half = locale.startsWith('es') ? `${hour < 12 ? 'a' : 'p'}.\u00a0m.` : hour < 12 ? 'AM' : 'PM';
  return `${hour % 12 || 12}:${String(date.getMinutes()).padStart(2, '0')}\u00a0${half}`;
}
