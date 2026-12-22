/**
 * What to tell a person when the server didn't do it. Its own messages are in English and for developers, so only the
 * kind of failure is used: no connection, or the sentence of the screen.
 */
export function apiError(t: (key: string) => string, error: any, sentence: string): string {
  return t(error?.statusCode === 0 ? 'errors.network' : sentence);
}
