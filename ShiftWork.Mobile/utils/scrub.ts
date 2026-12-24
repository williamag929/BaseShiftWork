/**
 * Takes out of an error text what could say who or where: addresses, tokens, numbers, quoted values and the query of
 * a link. The server does the same again (ReportScrubber.cs); keep both alike.
 */
export function scrub(text: string): string {
  return text
    .replace(/((?:\b[a-z][a-z0-9+.\-]*:\/\/|\/)[^\s?#"'()<>]*)[?#][^\s"'()<>]*/gi, (match, path) => path + (/(?::\d+){1,2}$/.exec(match)?.[0] ?? ''))
    .replace(/\bbearer\s+[A-Za-z0-9._~+/=\-]+/gi, 'Bearer [token]')
    .replace(/eyJ[A-Za-z0-9_\-]+\.[A-Za-z0-9_\-]+\.[A-Za-z0-9_\-]*/g, '[token]')
    .replace(/Expo(?:nent)?PushToken\[[^\]]*\]/g, '[token]')
    .replace(/[\p{L}\p{M}\p{N}._%+\-]+@[\p{L}\p{M}\p{N}.\-]+\.\p{L}{2,}/gu, '[email]')
    .replace(/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/gi, '[id]')
    .replace(/[A-Za-z0-9_\-]{32,}/g, (word) => (/\d/.test(word) && /[A-Za-z]/.test(word) ? '[token]' : word))
    .replace(/"[^"\r\n]*"/g, '"[text]"')
    // A name in the code, such as a property that is missing, is what makes the error readable.
    .replace(/'[^'\r\n]*'/g, (quoted) => (/^'[A-Za-z_$][A-Za-z0-9_$.]*'$/.test(quoted) ? quoted : "'[text]'"))
    .replace(/-?\d{1,3}\.\d{3,}/g, '[number]')
    .replace(/\d[\d ().\-]{7,}\d/g, '[number]')
    // The first alternative keeps the line and column of a stack trace.
    .replace(/(:\d+:\d+)(\)|\r?$)|\d{4,}/gm, (match, position) => (position ? match : '[number]'));
}
