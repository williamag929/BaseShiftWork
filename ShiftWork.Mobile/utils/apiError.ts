import { numberText } from '@/utils/numbers';

/**
 * What to tell a person when the server didn't do it. Its own messages are in English and for developers, so only its
 * codes and the kind of failure are used: else the sentence of the screen.
 */
const PUNCH: Record<string, string> = {
  punch_refused: 'punch.refused_text',
  NFC_REQUIRED: 'punch.refused_nfc',
  ALREADY_ON_SHIFT: 'punch.already_in',
  NOT_ON_SHIFT: 'punch.not_in',
  SITE_NOT_FOUND: 'punch.refused_text',
  EVENT_DATE_INVALID: 'punch.refused_text',
};

/** The codes of the X-Problem-Codes header, and the words each one takes. */
const PROBLEMS = new Set([
  'overlap', 'min_rest', 'max_daily', 'max_weekly', 'max_consecutive', 'shift_not_found', 'shift_cancelled', 'shift_ended',
  'already_covered', 'shift_changed', 'ask_manager', 'publish_first', 'person_not_found', 'person_inactive', 'already_has_shift',
  'person_time_off', 'time_off_overlap', 'time_off_taken', 'dates_backwards', 'times_backwards', 'request_not_found',
  'request_closed', 'already_decided', 'not_saved', 'time_off_own_only', 'time_off_cancel_own', 'not_linked', 'report_not_found',
  'report_approved', 'report_changed', 'photos_and_notes_only', 'note_empty', 'invite_needs_email', 'more_access',
  'role_more_access', 'email_more_access', 'invite_not_accepted', 'punch_recorded', 'own_hours', 'punches_unfinished',
]);

type Translate = (key: string, vars?: Record<string, string>) => string;

/** The reason, in the words of the app, or null when the server named none it knows. */
export function knownError(t: Translate, error: any): string | null {
  if (PUNCH[error?.code]) return t(PUNCH[error.code]);
  const said = String(error?.problems ?? '').split(',').flatMap((code) => {
    const [name, value] = code.split(':');
    if (!PROBLEMS.has(name)) return [];
    if (value === undefined) return [t(`problem.${name}`)];
    // The server writes "40.00"; the app writes its own numbers.
    return [t(`problem.${name}`, { value: numberText(Number(value)) || value })];
  });
  return said.length ? [...new Set(said)].join('\n') : null;
}

export function apiError(t: Translate, error: any, sentence: string): string {
  return knownError(t, error) ?? t(error?.statusCode === 0 ? 'errors.network' : sentence);
}
