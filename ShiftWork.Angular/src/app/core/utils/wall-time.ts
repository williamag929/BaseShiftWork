/**
 * Planned times are wall-clock digits stored as if they were UTC: 7:00 at the site is 07:00Z.
 * Returns the real moment for those digits in the site's time zone (the browser's when unknown).
 */
export function wallDigitsToInstant(digits: Date, timeZone?: string | null): Date {
  const wall = digits.getTime();
  let instant = wall - offsetMs(wall, timeZone);
  // The offset can differ on the other side of a clock change, so check it again there.
  instant = wall - offsetMs(instant, timeZone);
  return new Date(instant);
}

function offsetMs(instant: number, timeZone?: string | null): number {
  const parts = formatter(timeZone).formatToParts(new Date(instant));
  const part = (type: string) => Number(parts.find(p => p.type === type)?.value);
  return Date.UTC(part('year'), part('month') - 1, part('day'), part('hour'), part('minute'), part('second')) - instant;
}

function formatter(timeZone?: string | null): Intl.DateTimeFormat {
  const options: Intl.DateTimeFormatOptions = {
    year: 'numeric', month: 'numeric', day: 'numeric', hour: 'numeric', minute: 'numeric', second: 'numeric', hourCycle: 'h23'
  };
  try {
    return new Intl.DateTimeFormat('en-US', { ...options, timeZone: timeZone || undefined });
  } catch {
    return new Intl.DateTimeFormat('en-US', options);
  }
}
