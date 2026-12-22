import { localDay } from '../date.utils';

describe('localDay', () => {
  it('uses the calendar day of the phone, morning and evening', () => {
    expect(localDay(new Date(2027, 0, 5, 0, 5))).toBe('2027-01-05');
    expect(localDay(new Date(2027, 0, 5, 23, 55))).toBe('2027-01-05');
  });
});
