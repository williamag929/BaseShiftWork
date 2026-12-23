jest.mock('@/services/nfc-punch.service', () => ({ nfcPunchService: { punch: jest.fn() } }));
jest.mock('@/services/session', () => ({ hasSession: jest.fn(async () => true), getAccessToken: jest.fn(async () => 'a') }));
jest.mock('@/utils/storage.utils', () => ({ getUserData: jest.fn(async () => ({ personId: 1 })), getCompanyId: jest.fn(async () => 'co') }));
jest.mock('@/services/phone-punch.service', () => ({ phonePunchService: { punch: jest.fn() } }));
jest.mock('@/services/kiosk.service', () => ({ kioskService: {} }));
jest.mock('@/services/upload.service', () => ({ uploadService: {} }));
jest.mock('expo-file-system', () => ({ File: jest.fn(), Paths: {} }));
jest.mock('@/utils', () => ({
  getActiveClockInAt: jest.fn(async () => null),
  getQuickLocation: jest.fn(),
  saveActiveClockInAt: jest.fn().mockResolvedValue(undefined),
  clearActiveClockInAt: jest.fn().mockResolvedValue(undefined),
}));
jest.mock('@/hooks/queries', () => ({
  shiftEventsKey: (companyId: string, personId: number) => ['shiftEvents', companyId, personId],
}));
jest.mock('@/services/db', () => ({ dbService: { upsertShiftEvents: jest.fn().mockResolvedValue(undefined) } }));
jest.mock('expo-crypto', () => ({ randomUUID: jest.fn() }));
jest.mock('expo-device', () => ({ modelName: 'Pixel 8' }));
jest.mock('expo-haptics', () => ({
  notificationAsync: jest.fn(),
  NotificationFeedbackType: { Success: 'success', Error: 'error' },
}));

import React from 'react';
import { act, renderHook } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import * as Crypto from 'expo-crypto';
import { nfcPunchService } from '@/services/nfc-punch.service';
import { getQuickLocation, saveActiveClockInAt, clearActiveClockInAt } from '@/utils';
import { usePendingTagStore } from '@/store/pendingTagStore';
import { classifyNfcPunchError, useNfcPunch } from '../useNfcPunch';
import { outbox } from '@/services/punch-outbox';

const punchMock = nfcPunchService.punch as jest.Mock;
const uuidMock = Crypto.randomUUID as jest.Mock;
const result = (over: Partial<Record<string, unknown>> = {}) => ({
  eventLogId: 'id-1', eventType: 'clockin', eventDate: '2026-09-30T12:00:00Z', locationId: 10,
  locationName: 'North Tower', geofenceStatus: 'Inside', repeated: false, ...over,
});

function setup() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity }, mutations: { gcTime: Infinity } } });
  client.setQueryData(['shiftEvents', 'co', 1], []);
  const wrapper = ({ children }: { children: React.ReactNode }) => (
    <QueryClientProvider client={client}>{children}</QueryClientProvider>
  );
  const hook = renderHook(() => useNfcPunch('co', 1), { wrapper });
  return { client, hook };
}

beforeEach(async () => {
  await outbox.init();
  for (const kept of outbox.getSnapshot()) await outbox.dismiss(kept.eventLogId);
  jest.clearAllMocks();
  // mockReset, not just clear: leftover *Once values would leak between tests.
  punchMock.mockReset();
  usePendingTagStore.getState().setTagKey(null);
  uuidMock.mockReset();
  (getQuickLocation as jest.Mock).mockResolvedValue('1,2');
  uuidMock.mockReturnValueOnce('uuid-A').mockReturnValueOnce('uuid-B');
});

it('punches, shows success, and records the clock-in locally', async () => {
  punchMock.mockResolvedValue(result());
  const { client, hook } = setup();

  await act(() => hook.result.current.punch('KEY'));

  expect(punchMock).toHaveBeenCalledWith('co', expect.objectContaining({
    tagKey: 'KEY', eventLogId: 'uuid-A', geoLocation: '1,2', device: 'Pixel 8',
  }));
  expect(hook.result.current.state).toMatchObject({ status: 'success', result: result(), entry: { kind: 'tag' } });
  expect(saveActiveClockInAt).toHaveBeenCalledWith(new Date('2026-09-30T12:00:00Z').toISOString());
  expect(client.getQueryData<unknown[]>(['shiftEvents', 'co', 1])).toHaveLength(1);
});

it('clears the local clock-in after a clock-out', async () => {
  punchMock.mockResolvedValue(result({ eventType: 'clockout' }));
  const { hook } = setup();
  await act(() => hook.result.current.punch('KEY'));
  expect(clearActiveClockInAt).toHaveBeenCalled();
});

it('does not add a repeated tap to the event list', async () => {
  punchMock.mockResolvedValue(result({ repeated: true }));
  const { client, hook } = setup();
  await act(() => hook.result.current.punch('KEY'));
  expect(client.getQueryData<unknown[]>(['shiftEvents', 'co', 1])).toHaveLength(0);
});

it('posts without geoLocation when there is no fix', async () => {
  (getQuickLocation as jest.Mock).mockResolvedValue(null);
  punchMock.mockResolvedValue(result({ geofenceStatus: 'Unknown' }));
  const { hook } = setup();
  await act(() => hook.result.current.punch('KEY'));
  expect(punchMock.mock.calls[0][1].geoLocation).toBeUndefined();
  expect(hook.result.current.state.status).toBe('success');
});

it('without signal the tap is kept with its time and sent later with the same id', async () => {
  punchMock.mockRejectedValueOnce({ statusCode: 0, message: 'Network error' });
  const { hook } = setup();

  await act(() => hook.result.current.punch('KEY'));
  expect(hook.result.current.state).toMatchObject({ status: 'waiting' });
  expect(outbox.getSnapshot()).toMatchObject([{ kind: 'tag', tagKey: 'KEY', eventLogId: 'uuid-A' }]);

  punchMock.mockResolvedValueOnce(result());
  await act(() => outbox.retryNow());
  expect(punchMock.mock.calls[1][1].eventLogId).toBe('uuid-A');
  expect(punchMock.mock.calls[1][1].eventDate).toBe(punchMock.mock.calls[0][1].eventDate);
  expect(outbox.getSnapshot()).toEqual([]);
});

it('ignores a second punch while one is in flight', async () => {
  let resolve!: (v: unknown) => void;
  punchMock.mockReturnValue(new Promise((r) => { resolve = r; }));
  const { hook } = setup();

  let first!: Promise<void>;
  act(() => { first = hook.result.current.punch('KEY'); });
  await act(() => hook.result.current.punch('KEY'));
  resolve(result());
  await act(() => first);

  expect(punchMock).toHaveBeenCalledTimes(1);
});

it('a reset during the GPS wait does not crash the in-flight punch', async () => {
  let resolveGps!: (v: string | null) => void;
  (getQuickLocation as jest.Mock).mockReturnValue(new Promise((r) => { resolveGps = r; }));
  punchMock.mockResolvedValue(result());
  const { hook } = setup();

  let first!: Promise<void>;
  act(() => { first = hook.result.current.punch('KEY'); });
  act(() => hook.result.current.reset());
  resolveGps('1,2');
  await act(() => first);

  expect(punchMock.mock.calls[0][1].eventLogId).toBe('uuid-A');
  expect(hook.result.current.state.status).toBe('success');
});

it('keeps the tap, with its time, when the session has ended (401)', async () => {
  punchMock.mockRejectedValue({ statusCode: 401, message: 'Unauthorized' });
  const { hook } = setup();
  await act(() => hook.result.current.punch('KEY'));
  expect(hook.result.current.state).toMatchObject({ status: 'error', kind: 'signed_out' });
  expect(outbox.getSnapshot()).toMatchObject([{ tagKey: 'KEY', status: 'pending' }]);
  // Kept, so it is not punched a second time after signing in.
  expect(usePendingTagStore.getState().tagKey).toBeNull();
});

describe('classifyNfcPunchError', () => {
  it.each([
    [{ statusCode: 0 }, 'offline'],
    [{ statusCode: 404 }, 'unknown_tag'],
    [{ statusCode: 401 }, 'signed_out'],
    [{ statusCode: 409, code: 'ALREADY_ON_SHIFT' }, 'already_in'],
    [{ statusCode: 409, code: 'NOT_ON_SHIFT' }, 'not_in'],
    [{ statusCode: 403, code: 'punch_refused' }, 'review'],
    [{ statusCode: 400 }, 'rejected'],
    [{ statusCode: 403 }, 'rejected'],
    [{ statusCode: 409 }, 'failed'],
    [new Error('x'), 'failed'],
    [undefined, 'failed'],
  ])('%p → %s', (err, kind) => {
    expect(classifyNfcPunchError(err)).toBe(kind);
  });
});

it('a tap that needs the second step waits, and trying again sends the same one', async () => {
  punchMock.mockRejectedValueOnce({ statusCode: 403, code: 'second_step_required' }).mockResolvedValueOnce(result());
  const { client, hook } = setup();
  await act(() => hook.result.current.punch('KEY'));
  expect(hook.result.current.state).toMatchObject({ status: 'error', kind: 'second_step' });
  expect(client.getQueryData(['shiftEvents', 'co', 1])).toEqual([]);
  await act(() => hook.result.current.punch('KEY'));
  expect(punchMock.mock.calls[1][1]).toMatchObject({ eventLogId: 'uuid-A', eventDate: punchMock.mock.calls[0][1].eventDate });
});
