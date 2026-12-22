import { hasStarted } from '@/utils/shift.utils';

const shift = (startDate: string) => ({ startDate } as any);
// Schedules carry the site's wall clock written as UTC: 7:00 there is 07:00Z here.
it('knows a shift already began by the clock on the wall', () => {
  expect(hasStarted(shift('2026-12-22T07:00:00Z'), new Date(2026, 11, 22, 10, 51))).toBe(true);
  expect(hasStarted(shift('2026-12-22T07:00:00Z'), new Date(2026, 11, 22, 6, 59))).toBe(false);
});
