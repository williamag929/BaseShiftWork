import { requestDay } from './request-day';

it('a day off is the same day everywhere: midnight UTC is that date, not the evening before', () => {
  const day = requestDay('2026-12-28T00:00:00Z');
  expect([day.getFullYear(), day.getMonth(), day.getDate()]).toEqual([2026, 11, 28]);
});

it('older requests saved with a local hour keep their local day', () => {
  const local = new Date(2026, 11, 28, 9, 30);
  expect(requestDay(local.toISOString()).toDateString()).toBe(local.toDateString());
});
