import { hoursToApprove, teamWeek } from '../team';

const s = (scheduleId: number, day: number, personId: number, site: string, status = 'published') =>
  ({ scheduleId, personId, status, locationId: site === 'A' ? 1 : 2, locationName: site, startDate: `2027-01-${day}T07:00:00Z`, endDate: `2027-01-${day}T15:00:00Z` }) as any;

it('groups the week by day and site, and a day with one draft is a draft', () => {
  const week = teamWeek([s(3, 12, 9, 'B'), s(1, 11, 7, 'A'), s(2, 11, 8, 'A', 'unpublished'), s(4, 11, 7, 'B')]);
  expect(week.map((d) => [d.day, d.drafts.map((x) => x.scheduleId), d.sites.map((x) => [x.name, x.people])])).toEqual([
    ['2027-01-11', [2], [['A', [7, 8]], ['B', [7]]]],
    ['2027-01-12', [], [['B', [9]]]],
  ]);
});

it('takes only unpublished schedules for drafts, whatever else the web calls them', () => {
  const [day] = teamWeek([s(1, 11, 7, 'A', 'open'), s(2, 11, 8, 'A', 'Locked')]);
  expect(day.drafts).toEqual([]);
});

it('offers only the days with nothing unusual, and never the hours of who approves', () => {
  const row = (o: object) => ({ day: '2027-01-04T00:00:00', personId: 7, personName: 'Luis', totalHours: 8, status: 'shifted', issue: null, minStartTime: 'x', maxEndTime: 'y', ...o }) as any;
  const found = hoursToApprove([
    row({}), row({ personId: 8, totalHours: 7.5 }),
    row({ personId: 9, issue: 'missing-clock-out' }),
    row({ personId: 10, status: 'approved' }),
    row({ personId: 11, status: 'approved', changedAfterApproval: true }),
    row({ personId: 5 }),
    row({ personId: 12, totalHours: 0 }),
  ], 5);
  expect(found.ready.map((r) => r.personId)).toEqual([7, 8]);
  expect(found.toReview).toBe(2);
  expect(found.odd.map((r) => [r.personId, r.issue ?? 'changed'])).toEqual([[9, 'missing-clock-out'], [11, 'changed']]);
});

it('leaves a person with an unusual row in the same day for review', () => {
  const row = (o: object) => ({ day: '2027-01-04T00:00:00', personId: 7, personName: 'Luis', totalHours: 4, status: 'shifted', issue: null, minStartTime: 'x', maxEndTime: 'y', ...o }) as any;
  expect(hoursToApprove([row({}), row({ locationId: 2, issue: 'auto-clock-out' })], 5)).toMatchObject({ ready: [], toReview: 1, odd: [{ personId: 7, issue: 'auto-clock-out', totalHours: 8 }] });
});

it('who is still working is neither ready nor odd', () => {
  const row = (o: object) => ({ day: '2027-01-04T00:00:00', personId: 7, personName: 'Luis', totalHours: 0, status: 'shifted', issue: 'open', ...o }) as any;
  const found = hoursToApprove([row({})], 5);
  expect([found.ready, found.odd, found.toReview]).toEqual([[], [], 0]);
  expect(found.working.map((r) => r.personId)).toEqual([7]);
});
