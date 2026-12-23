const mockDrain = jest.fn(async () => {});
const mockRetry = jest.fn(async () => {});
let mockNetwork: (s: { isConnected: boolean }) => void = () => {};
let mockState: (s: string) => void = () => {};
const mockUnlock = jest.fn(async () => {});
jest.mock('@/services/punch-outbox', () => ({ outbox: { drain: () => mockDrain(), retryNow: () => mockRetry() } }));
jest.mock('@/services/session', () => ({ unlockForBackground: () => mockUnlock() }));
jest.mock('expo-network', () => ({ addNetworkStateListener: (l: any) => { mockNetwork = l; return { remove: jest.fn() }; } }));
jest.mock('expo-task-manager', () => ({ defineTask: jest.fn() }));
jest.mock('expo-background-task', () => ({ registerTaskAsync: jest.fn(async () => {}), BackgroundTaskResult: { Success: 1 } }));
jest.mock('@/utils/logger', () => ({ logger: { warn: jest.fn() } }));

import { AppState } from 'react-native';
import { startPunchSender } from '@/services/punch-sender';

beforeEach(() => {
  jest.useFakeTimers();
  jest.clearAllMocks();
  jest.spyOn(AppState, 'addEventListener').mockImplementation((_: any, l: any) => { mockState = l; return { remove: jest.fn() } as any; });
});

it('sends at start, every few seconds, when brought to the front and when the signal returns, until stopped', async () => {
  const stop = startPunchSender();
  await Promise.resolve();
  expect(mockDrain).toHaveBeenCalledTimes(1);
  jest.advanceTimersByTime(15_000);
  mockState('active');
  expect(mockDrain).toHaveBeenCalledTimes(3);
  mockNetwork({ isConnected: true });
  expect(mockRetry).toHaveBeenCalledTimes(1);
  stop();
  jest.advanceTimersByTime(60_000);
  expect(mockDrain).toHaveBeenCalledTimes(3);
});

it('lets the background read the sign-in', () => {
  startPunchSender()();
  expect(mockUnlock).toHaveBeenCalled();
});
