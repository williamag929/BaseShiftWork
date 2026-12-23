import { copyWeek, draftOf, toPlan, usualHours } from '@/utils/shiftPlan';

const found = (day: string, personId: number, start = '07:00', end = '15:00', locationId = 1, status = 'published') =>
  ({ scheduleId: personId, personId, status, startDate: `${day}T${start}:00Z`, endDate: `${day}T${end}:00Z`, location: { locationId }, areaId: 2 });

describe('usualHours', () => {
  it('takes the hours a site has most often', () => {
    const history = [found('2027-03-01', 1, '06:00', '14:00'), found('2027-03-02', 2, '06:00', '14:00'), found('2027-03-03', 3, '09:00', '17:00'), found('2027-03-03', 4, '10:00', '18:00', 2)].map(toPlan);
    expect(usualHours(history, 1)).toEqual({ start: '06:00', end: '14:00' });
    expect(usualHours(history, 2)).toEqual({ start: '10:00', end: '18:00' });
  });

  it('answers a plain day for a company with nothing yet', () => {
    expect(usualHours([], 1)).toEqual({ start: '07:00', end: '15:00' });
  });
});

describe('copyWeek', () => {
  it('moves last week to the same weekdays and leaves out who already has that day', () => {
    const last = [found('2027-03-08', 1), found('2027-03-09', 2), found('2027-03-09', 3, '07:00', '15:00', 1, 'void')].map(toPlan);
    const next = [found('2027-03-16', 2, '12:00', '20:00', 2, 'unpublished')].map(toPlan);
    expect(copyWeek(last, next).map((p) => [p.day, p.personId, p.locationId, p.areaId, p.scheduleId])).toEqual([['2027-03-15', 1, 1, 2, undefined]]);
  });
});

describe('copyWeek, what stays behind', () => {
  it('does not copy a draft nor a shift of several days', () => {
    const last = [found('2027-03-08', 1, '07:00', '15:00', 1, 'unpublished'), { ...found('2027-03-09', 2), endDate: '2027-03-12T15:00:00Z' }].map(toPlan);
    expect(last[1].multiDay).toBe(true);
    expect(toPlan(found('2027-03-09', 3, '22:00', '06:00')).multiDay).toBeFalsy();
    expect(copyWeek(last, [])).toEqual([]);
  });
});

describe('draftOf', () => {
  it('sends the wall clock of the site, with a night ending the next day', () => {
    expect(draftOf({ personId: 1, locationId: 4, areaId: 0, day: '2027-03-31', start: '22:00', end: '06:00' }))
      .toEqual({ scheduleId: undefined, personId: 1, locationId: 4, start: '2027-03-31T22:00:00Z', end: '2027-04-01T06:00:00Z' });
  });
});
