const mockKept: any[] = [];
jest.mock('@/services/db', () => ({ get dbService() { return require('@/services').dbService; } }));
jest.mock('@/services', () => ({
  shiftEventService: { getPersonShiftEvents: jest.fn(), clockOut: jest.fn(), clockIn: jest.fn() },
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
jest.mock('@/utils', () => ({ getCurrentLocation: jest.fn(), saveActiveClockInAt: jest.fn(), clearActiveClockInAt: jest.fn() }));
jest.mock('expo-haptics', () => ({ notificationAsync: jest.fn(), NotificationFeedbackType: {} }));
jest.mock('expo-device', () => ({ modelName: 'x' }));
import { act, renderHook, waitFor } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { type ReactNode } from 'react';
import { shiftEventService } from '@/services';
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
  (shiftEventService.clockOut as jest.Mock).mockResolvedValue({ eventLogId: '2', eventType: 'clockout', eventDate: '2026-12-22T15:52:00Z' });
  const online = open();
  await waitFor(() => expect(online.result.current.events.data).toHaveLength(1));
  expect(online.result.current.events.fromPhone).toBe(false);
  await act(async () => { await online.result.current.clock.mutateAsync({ companyId: 'c', personId: 1, isClockedIn: true }); });

  read.mockRejectedValue(new Error('no signal'));
  const reopened = open();
  await waitFor(() => expect(reopened.result.current.events.data?.[0].eventType).toBe('clockout'));
  expect(reopened.result.current.events.fromPhone).toBe(true);
});
