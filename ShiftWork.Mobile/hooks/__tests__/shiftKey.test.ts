import { shiftKey } from '@/utils/shift.utils';

it('three schedules without a shift number stay three', () => {
  const found = [1, 2, 3].map((scheduleId) => ({ scheduleId }) as any);
  expect(new Set(found.map(shiftKey)).size).toBe(3);
  expect(shiftKey({ scheduleId: 1, scheduleShiftId: 1 } as any)).not.toBe(shiftKey({ scheduleId: 1 } as any));
});
