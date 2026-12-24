const mockKept: any[] = [];
jest.mock('@/services/db', () => ({ get dbService() { return require('@/services').dbService; } }));
jest.mock('@/services', () => ({
  shiftEventService: { getPersonShiftEvents: jest.fn() },
  dbService: {
    upsertShiftEvents: jest.fn(async (events: any[]) => { mockKept.push(...events); }),
    getRecentEvents: jest.fn(async () => mockKept),
  },
}));
jest.mock('@/services/schedule.service', () => ({ scheduleService: {} }));
jest.mock('@/services/location.service', () => ({ locationService: {} }));
jest.mock('@/services/time-off-request.service', () => ({ timeOffRequestService: {} }));
jest.mock('@/services/nfc-punch.service', () => ({ nfcPunchService: {} }));
jest.mock('@/services/upload.service', () => ({ uploadService: {} }));
jest.mock('@/services/company-settings.service', () => ({ companySettingsService: {} }));
jest.mock('@/utils', () => ({
  getQuickLocation: jest.fn(async () => '1,2'), getActiveClockInAt: jest.fn(async () => null),
  saveActiveClockInAt: jest.fn(), clearActiveClockInAt: jest.fn(),
}));
jest.mock('@/services/session', () => ({ hasSession: jest.fn(async () => true), getAccessToken: jest.fn(async () => 'a') }));
jest.mock('@/utils/storage.utils', () => ({ getUserData: jest.fn(async () => ({ personId: 1 })), getCompanyId: jest.fn(async () => 'c') }));
jest.mock('@/services/phone-punch.service', () => ({ phonePunchService: { punch: jest.fn() } }));
jest.mock('@/services/kiosk.service', () => ({ kioskService: {} }));
jest.mock('expo-crypto', () => { let n = 0; return { randomUUID: () => `kept-${++n}` }; });
jest.mock('expo-file-system', () => ({ File: jest.fn(), Paths: {} }));
jest.mock('expo-haptics', () => ({ notificationAsync: jest.fn(), NotificationFeedbackType: {} }));
jest.mock('expo-device', () => ({ modelName: 'x' }));
import { act, renderHook, waitFor } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { type ReactNode } from 'react';
import { shiftEventService } from '@/services';
import { clearActiveClockInAt, saveActiveClockInAt } from '@/utils';
import { phonePunchService } from '@/services/phone-punch.service';
import { outbox } from '@/services/punch-outbox';
import { useClockMutation, useShiftEvents } from '@/hooks/queries';

const read = shiftEventService.getPersonShiftEvents as jest.Mock;
const open = () => {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity }, mutations: { gcTime: Infinity } } });
  return renderHook(() => ({ events: useShiftEvents('c', 1), clock: useClockMutation() }), {
    wrapper: ({ children }: { children: ReactNode }) => <QueryClientProvider client={client}>{children}</QueryClientProvider>,
  });
};

it('remembers a punch on the phone, so without signal it does not say you are still on the clock', async () => {
  read.mockResolvedValue([{ eventLogId: '1', eventType: 'clockin', eventDate: '2026-12-22T15:51:00Z' }]);
  (phonePunchService.punch as jest.Mock).mockResolvedValue({ eventLogId: '2', eventType: 'clockout', eventDate: '2026-12-22T15:52:00Z' });
  const online = open();
  await waitFor(() => expect(online.result.current.events.data).toHaveLength(1));
  expect(online.result.current.events.fromPhone).toBe(false);
  await act(async () => { await online.result.current.clock.mutateAsync({ companyId: 'c', personId: 1, isClockedIn: true }); });

  read.mockRejectedValue(new Error('no signal'));
  const reopened = open();
  await waitFor(() => expect(reopened.result.current.events.data?.[0].eventType).toBe('clockout'));
  expect(reopened.result.current.events.fromPhone).toBe(true);
});

it('without signal keeps the punch with its time, shows it as waiting, and sends it once when it can', async () => {
  mockKept.length = 0;
  const send = phonePunchService.punch as jest.Mock;
  send.mockReset().mockRejectedValue({ statusCode: 0 });
  read.mockResolvedValue([]);
  const app = open();
  await waitFor(() => expect(app.result.current.events.data).toEqual([]));

  let done: any;
  await act(async () => { done = await app.result.current.clock.mutateAsync({ companyId: 'c', personId: 1, isClockedIn: false }); });
  expect(done).toMatchObject({ status: 'waiting', eventType: 'clockin' });
  await waitFor(() => expect(app.result.current.events.data?.[0]).toMatchObject({ eventType: 'clockin', pending: true }));
  const first = send.mock.calls[0][1];
  expect(first).toMatchObject({ personId: 1, eventType: 'clockin', geoLocation: '1,2' });

  send.mockImplementation(async (_company: string, p: any) => ({ eventLogId: p.eventLogId, eventType: p.eventType, eventDate: p.eventDate }));
  await act(() => outbox.retryNow());
  expect(send).toHaveBeenCalledTimes(2);
  expect(send.mock.calls[1][1]).toMatchObject({ eventLogId: first.eventLogId, eventDate: first.eventDate });
  expect(outbox.getSnapshot()).toEqual([]);
});

it('a punch refused while the person is looking is told at once and not left in the queue', async () => {
  (phonePunchService.punch as jest.Mock).mockReset().mockRejectedValue({ statusCode: 403, code: 'NFC_REQUIRED' });
  read.mockResolvedValue([]);
  const app = open();
  await expect(act(() => app.result.current.clock.mutateAsync({ companyId: 'c', personId: 1, isClockedIn: false }))).rejects.toMatchObject({ code: 'NFC_REQUIRED' });
  expect(outbox.getSnapshot()).toEqual([]);
});

it('a clock-in refused later no longer counts as being on the clock', async () => {
  const send = phonePunchService.punch as jest.Mock;
  send.mockReset().mockRejectedValue({ statusCode: 0 });
  read.mockResolvedValue([]);
  const app = open();
  await act(async () => { await app.result.current.clock.mutateAsync({ companyId: 'c', personId: 1, isClockedIn: false }); });
  expect(saveActiveClockInAt).toHaveBeenCalled();
  (clearActiveClockInAt as jest.Mock).mockClear();

  send.mockRejectedValue({ statusCode: 403, code: 'punch_refused' });
  await act(() => outbox.retryNow());

  expect(clearActiveClockInAt).toHaveBeenCalled();
  await waitFor(() => expect(app.result.current.events.data).toEqual([]));
});

it('an approved day off is not a punch: it neither ends the shift nor shows among the punches', async () => {
  read.mockResolvedValue([
    { eventLogId: '9', eventType: 'timeoff', eventDate: '2026-12-22T17:00:00Z' },
    { eventLogId: '8', eventType: 'sick', eventDate: '2026-12-22T16:00:00Z' },
    { eventLogId: '1', eventType: 'clockin', eventDate: '2026-12-22T15:51:00Z' },
  ]);
  const app = open();
  await waitFor(() => expect(app.result.current.events.data?.map((e: any) => e.eventLogId)).toEqual(['1']));
});
