import { wallDigitsToInstant } from './wall-time';

describe('wallDigitsToInstant', () => {
  const at = (digits: string, zone: string) => wallDigitsToInstant(new Date(digits), zone).toISOString();

  it('reads the digits in the site time zone', () => {
    expect(at('2027-01-05T07:00:00Z', 'America/Los_Angeles')).toBe('2027-01-05T15:00:00.000Z');
    expect(at('2027-07-05T07:00:00Z', 'America/New_York')).toBe('2027-07-05T11:00:00.000Z');
  });

  it('is right on the day the clocks change', () => {
    expect(at('2027-03-14T01:00:00Z', 'America/New_York')).toBe('2027-03-14T06:00:00.000Z');
    expect(at('2027-03-14T04:00:00Z', 'America/New_York')).toBe('2027-03-14T08:00:00.000Z');
  });
});
