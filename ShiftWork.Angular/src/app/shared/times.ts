import { formatDate } from '@angular/common';
import { LOCALE_ID, Pipe, PipeTransform, inject } from '@angular/core';

/**
 * Times as people read them, on a 12-hour clock. The locale's own presets give 24 hours in Spanish.
 * Not for CSV files, inputs or anything sent to the server.
 */
type When = Date | string | number | null | undefined;

const write = (value: When, format: string, locale: string, timeZone?: string): string =>
  value === null || value === undefined || value === '' ? '' : formatDate(value, format, locale, timeZone);

export const clockTime = (value: When, locale: string, timeZone?: string): string => write(value, 'h:mm a', locale, timeZone);

/** Day and time, with the year only when it is not this one. */
export function dayTime(value: When, locale: string, timeZone?: string): string {
  const thisYear = write(value, 'y', locale, timeZone) === String(new Date().getFullYear());
  const day = locale.startsWith('es') ? 'd MMM' : 'MMM d';
  return write(value, `${day}${thisYear ? '' : locale.startsWith('es') ? ' y' : ', y'}, h:mm a`, locale, timeZone);
}

/** Rewrites every HH:mm of a text the server wrote. */
export const wallTimes = (text: string | null | undefined, locale: string): string =>
  (text ?? '').replace(/\b([01]\d|2[0-3]):([0-5]\d)(?::[0-5]\d)?\b/g, (_, hours, minutes) => clockTime(new Date(2000, 0, 1, +hours, +minutes), locale));

@Pipe({ name: 'lzTime' })
export class TimePipe implements PipeTransform {
  private readonly locale = inject(LOCALE_ID);
  transform(value: When, timeZone?: string): string { return clockTime(value, this.locale, timeZone); }
}

@Pipe({ name: 'lzDayTime' })
export class DayTimePipe implements PipeTransform {
  private readonly locale = inject(LOCALE_ID);
  transform(value: When, timeZone?: string): string { return dayTime(value, this.locale, timeZone); }
}

@Pipe({ name: 'lzWall' })
export class WallTimesPipe implements PipeTransform {
  private readonly locale = inject(LOCALE_ID);
  transform(text: string | null | undefined): string { return wallTimes(text, this.locale); }
}

export const TIME_PIPES = [TimePipe, DayTimePipe, WallTimesPipe] as const;
