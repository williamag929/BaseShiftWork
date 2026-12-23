const mockSchedule = jest.fn(async (_: any) => 'id');
const mockCancel = jest.fn(async (_: string) => {});
jest.mock('expo-notifications', () => ({
  scheduleNotificationAsync: (a: any) => mockSchedule(a), cancelScheduledNotificationAsync: (a: string) => mockCancel(a),
  SchedulableTriggerInputTypes: { DATE: 'date' },
}));
jest.mock('@/i18n', () => ({ translate: (k: string) => k }));

import { punchReminders } from '@/services/punch-reminders';
import type { PunchEntry } from '@/services/punch-outbox.service';

const NOW = Date.parse('2026-12-23T13:00:00Z');
const entry = (over: Partial<PunchEntry> = {}) => ({ eventLogId: 'a', eventDate: '2026-12-23T13:00:00Z', status: 'pending', ...over }) as PunchEntry;
const tick = () => new Promise((r) => setImmediate(r));

beforeEach(() => jest.clearAllMocks());

it('reminds hours later of a punch that still waits, and forgets it once sent', async () => {
  const update = punchReminders(() => NOW, () => false);
  update([entry()]);
  update([entry({ attempts: 2 })]);
  await tick();
  expect(mockSchedule).toHaveBeenCalledTimes(1);
  expect(mockSchedule.mock.calls[0][0]).toMatchObject({ identifier: 'punch-a', trigger: { type: 'date', date: new Date(NOW + 3 * 3_600_000) } });
  update([]);
  await tick();
  expect(mockCancel).toHaveBeenCalledWith('punch-a');
});

it('tells at once about a refusal nobody is looking at', async () => {
  const update = punchReminders(() => NOW, () => false);
  update([entry({ status: 'failed' })]);
  update([entry({ status: 'failed' })]);
  await tick();
  expect(mockSchedule).toHaveBeenCalledTimes(1);
  expect(mockSchedule.mock.calls[0][0]).toMatchObject({ identifier: 'punch-refused-a', trigger: null });
});

it('says nothing about a refusal that is on the screen, and does not remind twice after a restart', async () => {
  const update = punchReminders(() => NOW + 24 * 3_600_000, () => true);
  update([entry(), entry({ eventLogId: 'b', status: 'failed' })]);
  await tick();
  expect(mockSchedule).not.toHaveBeenCalled();
});
