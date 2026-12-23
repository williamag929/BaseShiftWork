import { formatScheduleTime, formatTime, setDateLocale } from '@/utils/date.utils';

const plain = (text: string) => text.replace(/\s+/g, ' ');
afterEach(() => setDateLocale('en'));

it.each([['es', /^3:30 p\. ?m\.$/], ['en', /^3:30 PM$/]] as const)('writes a schedule time and a clock time the same way (%s)', (locale, written) => {
  setDateLocale(locale);
  expect(plain(formatScheduleTime('2027-01-04T15:30:00Z'))).toMatch(written);
  expect(plain(formatScheduleTime('2027-01-04T15:30:00Z'))).toBe(plain(formatTime(new Date(2027, 0, 4, 15, 30))));
});
