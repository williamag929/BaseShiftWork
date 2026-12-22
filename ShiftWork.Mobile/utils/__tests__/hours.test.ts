import { requestDay, startOfWeek, workedHours } from '../hours';

const e = (eventType: string, eventDate: string) => ({ eventType, eventDate }) as any;
const from = new Date('2027-01-03T00:00:00Z'); const to = new Date('2027-01-10T00:00:00Z');

it('adds up the closed punches of the week, in any order', () => {
  expect(workedHours([
    e('clockout', '2027-01-05T19:30:00Z'), e('clockin', '2027-01-05T12:00:00Z'),
    e('clockin', '2027-01-04T12:00:00Z'), e('clockout', '2027-01-04T20:00:00Z'),
    e('clockin', '2026-12-30T12:00:00Z'), e('clockout', '2026-12-30T20:00:00Z'),
    e('clockin', '2027-01-06T12:00:00Z'),
  ], from, to)).toBe(15.5);
});

it('counts the open punch until now when it is asked to', () => {
  expect(workedHours([e('clockin', '2027-01-06T12:00:00Z')], from, to, new Date('2027-01-06T15:00:00Z'))).toBe(3);
});

it('reads the day of a request the way the server does', () => {
  expect(requestDay('2027-01-11T00:00:00Z').getDate()).toBe(11);
  const phone = new Date(2027, 0, 11, 9, 30);
  expect(requestDay(phone.toISOString()).getDate()).toBe(11);
});

it('starts the week on Sunday', () => {
  const sunday = startOfWeek(new Date(2027, 0, 6, 15));
  expect([sunday.getDay(), sunday.getDate(), sunday.getHours()]).toEqual([0, 3, 0]);
});
