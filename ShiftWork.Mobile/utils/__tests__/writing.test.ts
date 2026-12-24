import { formatScheduleRange, formatTime, formatTimeRange, setDateLocale } from '@/utils/date.utils';
import { decimalFrom, numberText } from '@/utils/numbers';

// The spaces inside a time do not break, so that "a. m." never falls onto a line of its own.
const nbsp = (text: string) => text.replace(/_/g, '\u00a0');
afterEach(() => setDateLocale('en'));

describe('times', () => {
  it.each([
    ['es', 7, 0, '7:00_a._m.'], ['es', 15, 30, '3:30_p._m.'], ['es', 12, 0, '12:00_p._m.'], ['es', 0, 5, '12:05_a._m.'],
    ['en', 7, 0, '7:00_AM'], ['en', 15, 30, '3:30_PM'],
  ] as const)('are on a 12-hour clock in %s: %i:%i', (locale, hour, minute, written) => {
    setDateLocale(locale);
    expect(formatTime(new Date(2027, 0, 4, hour, minute))).toBe(nbsp(written));
  });

  it.each([
    ['es', '07:00', '15:30', '7:00_a._m. a 3:30_p._m.'],
    ['es', '07:00', '11:30', '7:00 a 11:30_a._m.'],
    ['es', '22:00', '06:00', '10:00_p._m. a 6:00_a._m.'],
    ['en', '07:00', '15:30', '7:00_AM – 3:30_PM'],
    ['en', '13:00', '17:00', '1:00 – 5:00_PM'],
  ] as const)('make a short range in %s: %s to %s', (locale, start, end, written) => {
    setDateLocale(locale);
    expect(formatTimeRange(start, end)).toBe(nbsp(written));
  });

  it('keeps both halves of a shift that ends on another day', () => {
    setDateLocale('es');
    expect(formatScheduleRange('2027-01-04T07:00:00Z', '2027-01-05T08:00:00Z')).toBe(nbsp('7:00_a._m. a 8:00_a._m.'));
    expect(formatScheduleRange('2027-01-04T07:00:00Z', '2027-01-04T08:00:00Z')).toBe(nbsp('7:00 a 8:00_a._m.'));
  });

  it('reads the hours of a schedule as the wall clock of the site, whatever the phone is set to', () => {
    setDateLocale('es');
    expect(formatScheduleRange('2027-01-04T07:00:00Z', '2027-01-04T15:30:00Z')).toBe(nbsp('7:00_a._m. a 3:30_p._m.'));
  });
});

describe('numbers', () => {
  it.each([
    ['es', 8.5, '8,5'], ['es', 7.93, '7,93'], ['es', 20.490000001, '20,49'], ['es', 8, '8'], ['es', -2.5, '-2,5'], ['es', 1.005, '1,01'],
    ['en', 8.5, '8.5'], ['en', 7.999, '8'], ['en', 40, '40'],
  ] as const)('are written as %s writes them: %d', (locale, value, written) => {
    setDateLocale(locale);
    expect(numberText(value)).toBe(written);
  });

  it('writes nothing for nothing', () => expect(numberText(null)).toBe(''));

  it.each([['1,5', 1.5], ['1.5', 1.5], [' 30 ', 30], [',5', 0.5]] as const)('takes %s as typed', (typed, value) => {
    expect(decimalFrom(typed)).toBe(value);
  });

  it.each(['', 'a', '1,2,3', '1.000,5'])('takes %s as no number', (typed) => expect(decimalFrom(typed)).toBeNull());
});
