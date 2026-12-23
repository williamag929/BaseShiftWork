/**
 * What to tell a person when the server didn't do it. Its own messages are in English and for developers, so only the
 * kind of failure is used: no connection, or the sentence of the screen.
 */
const PUNCH: Record<string, string> = {
  punch_refused: 'punch.refused_text',
  NFC_REQUIRED: 'punch.refused_nfc',
  ALREADY_ON_SHIFT: 'punch.already_in',
  NOT_ON_SHIFT: 'punch.not_in',
  SITE_NOT_FOUND: 'punch.refused_text',
  EVENT_DATE_INVALID: 'punch.refused_text',
};

export function apiError(t: (key: string) => string, error: any, sentence: string): string {
  if (PUNCH[error?.code]) return t(PUNCH[error.code]);
  return t(error?.statusCode === 0 ? 'errors.network' : sentence);
}
