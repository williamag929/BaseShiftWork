const mockRouter = { push: jest.fn() };
let mockTapped: (response: any) => void = () => {};
jest.mock('expo-router', () => ({ router: { push: (to: any) => mockRouter.push(to) } }));
jest.mock('expo-notifications', () => ({}));
jest.mock('@/services/notification.service', () => ({
  notificationService: {
    registerForPushNotifications: jest.fn().mockResolvedValue(null),
    addNotificationReceivedListener: () => ({ remove: jest.fn() }),
    addNotificationResponseReceivedListener: (f: any) => { mockTapped = f; return { remove: jest.fn() }; },
    getLastNotificationResponse: jest.fn().mockResolvedValue(null),
    clearBadgeCount: jest.fn(),
  },
}));
jest.mock('@/store/authStore', () => ({ useAuthStore: () => ({ companyId: '1', personId: 5, setDeviceToken: jest.fn() }) }));

import { renderHook } from '@testing-library/react-native';
import { useNotifications } from '@/hooks/useNotifications';

const tap = (data: object) => mockTapped({ notification: { request: { content: { data } } } });

it.each([
  [{ type: 'shift_open' }, '/(tabs)/dashboard'],
  [{ type: 'shift_offer_answer', shiftId: 12 }, { pathname: '/(tabs)/shift-edit', params: { id: '12' } }],
])('opens where %o is answered', (data, to) => {
  renderHook(() => useNotifications());
  tap(data);
  expect(mockRouter.push).toHaveBeenLastCalledWith(to);
});
