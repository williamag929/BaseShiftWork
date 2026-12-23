import { complete, endsNextDay, propose, toRequest } from '../correction';

const shift = (o: object = {}) => ({ clockInId: 'a', clockOutId: null, locationId: 1, start: '07:02', end: null, breakMinutes: null, issue: 'missing-clock-out', ...o }) as any;
const planned = (o: object = {}) => ({ startDate: '2027-01-04T07:00:00Z', endDate: '2027-01-04T15:30:00Z', locationId: 1, ...o }) as any;

it('proposes the scheduled time for the punch that is missing, and leaves the recorded one', () => {
  expect(propose([shift()], [planned()], '2027-01-04')).toEqual([shift({ end: '15:30' })]);
  expect(propose([shift({ clockInId: null, start: null, clockOutId: 'b', end: '15:40', issue: 'missing-clock-in' })], [planned()], '2027-01-04')![0])
    .toMatchObject({ start: '07:00', end: '15:40' });
});

it('proposes the scheduled end over a clock-out that the system set', () => {
  expect(propose([shift({ clockOutId: 'b', end: '23:59', issue: 'auto-clock-out' })], [planned()], '2027-01-04')![0].end).toBe('15:30');
});

it('proposes nothing when it cannot tell, or has nothing to change', () => {
  expect(propose([shift()], [], '2027-01-04')).toBeNull();
  expect(propose([shift()], [planned({ startDate: '2027-01-05T07:00:00Z' })], '2027-01-04')).toBeNull();
  expect(propose([shift()], [planned(), planned()], '2027-01-04')).toBeNull();
  expect(propose([shift({ issue: null, clockOutId: 'b', end: '15:00' })], [planned()], '2027-01-04')).toBeNull();
  expect(propose([shift(), shift({ clockInId: 'c', locationId: 2 })], [planned()], '2027-01-04')).toBeNull();
});

it('takes the schedule of the same site when the day has two', () => {
  expect(propose([shift({ locationId: 2 })], [planned(), planned({ locationId: 2, endDate: '2027-01-04T18:00:00Z' })], '2027-01-04')![0].end).toBe('18:00');
});

it('sends only what the server reads, with an empty break left to the company', () => {
  expect(toRequest([shift({ end: '15:30', breakMinutes: null, notes: [], workedMinutes: 3 })])).toEqual([
    { clockInId: 'a', clockOutId: null, locationId: 1, start: '07:02', end: '15:30', breakMinutes: null },
  ]);
});

it('knows when the day can be approved and when a shift runs past midnight', () => {
  expect(complete([shift()])).toBe(false);
  expect(complete([shift({ end: '15:00' })])).toBe(true);
  expect(complete([])).toBe(false);
  expect(endsNextDay(shift({ start: '22:00', end: '06:00' }))).toBe(true);
  expect(endsNextDay(shift())).toBe(false);
});
