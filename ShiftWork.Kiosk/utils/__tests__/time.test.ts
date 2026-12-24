import { clockTime } from '@/utils/time';

// The spaces inside a time do not break, so that "a. m." never falls onto a line of its own.
const nbsp = (text: string) => text.replace(/_/g, '\u00a0');

it.each([
  ['es', 7, 0, '7:00_a._m.'], ['es', 15, 30, '3:30_p._m.'], ['es', 12, 0, '12:00_p._m.'], ['es', 0, 5, '12:05_a._m.'],
  ['en', 7, 0, '7:00_AM'], ['en', 15, 30, '3:30_PM'],
] as const)('writes a 12-hour time in %s: %i:%i', (locale, hour, minute, written) => {
  expect(clockTime(new Date(2027, 0, 4, hour, minute), locale)).toBe(nbsp(written));
});
