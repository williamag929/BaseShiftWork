import { formatDate, formatNumber } from '@angular/common';
import { ShiftConflict } from 'src/app/core/models/replacement-request.model';

/** A rule a shift runs into, in words. */
export function whyText(c: ShiftConflict, locale: string): string {
  const number = (n: number | null | undefined) => (n == null ? '' : formatNumber(n, locale));
  const hours = number(c.hours);
  const limit = number(c.limit);
  const name = c.name ?? '';
  // A calendar day, so it is read without moving it to the zone of the browser.
  const date = c.date ? formatDate(c.date.slice(0, 10), 'mediumDate', locale) : '';
  switch (c.code) {
    case 'overlap': return $localize`:@@replacement.why_overlap:Has another shift at those hours`;
    case 'rest': return $localize`:@@replacement.why_rest:Less than ${limit}:LIMIT: h of rest since the shift before`;
    case 'daily_max': return $localize`:@@replacement.why_daily_max:Over ${limit}:LIMIT: h in one day`;
    case 'away': return $localize`:@@replacement.why_away:Has time off or is out sick that day`;
    case 'credential': return $localize`:@@replacement.why_credential:${name}:NAME: expired on ${date}:DATE:`;
    case 'inactive': return $localize`:@@replacement.why_inactive:Is no longer active`;
    case 'overtime': return $localize`:@@replacement.why_overtime:${hours}:HOURS: h that week: overtime starts at ${limit}:LIMIT:`;
    case 'weekly_max': return $localize`:@@replacement.why_weekly_max:${hours}:HOURS: h that week: the company's most is ${limit}:LIMIT:`;
    case 'consecutive': return $localize`:@@replacement.why_consecutive:Over ${limit}:LIMIT: days in a row`;
    case 'unknown_person': return $localize`:@@replacement.why_unknown_person:Isn't in this company any more`;
    default: return c.code;
  }
}
