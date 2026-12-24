const mockForget = jest.fn(async () => {});
const mockKeep = jest.fn(async (_others: (e: any) => boolean) => {});
jest.mock('@/store/authStore', () => ({ useAuthStore: { getState: () => ({ forget: mockForget }) } }));
jest.mock('@/services/punch-outbox', () => ({ outbox: { keep: (others: (e: any) => boolean) => mockKeep(others), getSnapshot: () => [] }, photoName: (ref: string) => ref, UNSENT_KEYS: ['punch_outbox_v1', 'punch_outbox_v1_unreadable'] }));
jest.mock('@/services/db', () => ({ dbService: { clear: jest.fn(async () => {}) } }));
jest.mock('@/services/biometricAuth.service', () => ({ biometricAuthService: { setEnabled: jest.fn(async () => {}) } }));
jest.mock('expo-notifications', () => ({ cancelAllScheduledNotificationsAsync: jest.fn(async () => {}), dismissAllNotificationsAsync: jest.fn(async () => {}) }));
jest.mock('expo-file-system', () => ({ Paths: { document: 'doc', cache: 'cache' }, Directory: class { list() { return []; } }, File: class {} }));

// The shared mock keeps nothing; this one does.
jest.mock('@react-native-async-storage/async-storage', () => {
  const kept = new Map<string, string>();
  return {
    __esModule: true,
    default: {
      getItem: jest.fn(async (k: string) => kept.get(k) ?? null),
      setItem: jest.fn(async (k: string, v: string) => { kept.set(k, v); }),
      removeItem: jest.fn(async (k: string) => { kept.delete(k); }),
      getAllKeys: jest.fn(async () => [...kept.keys()]),
      multiRemove: jest.fn(async (keys: string[]) => { keys.forEach((k) => kept.delete(k)); }),
      clear: jest.fn(async () => { kept.clear(); }),
    },
  };
});
import AsyncStorage from '@react-native-async-storage/async-storage';
import { wipeDevice } from '../wipe';
import { dbService } from '@/services/db';
import { biometricAuthService } from '@/services/biometricAuth.service';

it('leaves nothing of the person on the phone, and keeps the punches somebody else still has to send', async () => {
  await wipeDevice([{ companyId: 'A', personId: 3 }]);
  expect(dbService.clear).toHaveBeenCalled();
  expect(biometricAuthService.setEnabled).toHaveBeenCalledWith(false);
  expect(mockForget).toHaveBeenCalled();
  const stays = mockKeep.mock.calls[0][0];
  expect(stays({ companyId: 'A', personId: 3, status: 'pending' })).toBe(false);
  expect(stays({ companyId: 'A', personId: 4, status: 'pending' })).toBe(true);
  expect(stays({ companyId: 'A', personId: 4, status: 'failed' })).toBe(false);
});

it('goes on when one part cannot be erased', async () => {
  (dbService.clear as jest.Mock).mockRejectedValueOnce(new Error('locked'));
  await wipeDevice([]);
  expect(mockForget).toHaveBeenCalled();
});

it('never takes the unsent punches off the phone to write them back', async () => {
  await AsyncStorage.setItem('punch_outbox_v1', '[1]');
  await AsyncStorage.setItem('company_things', 'x');
  (AsyncStorage.clear as jest.Mock).mockClear();
  await wipeDevice([]);
  expect(AsyncStorage.clear).not.toHaveBeenCalled();
  expect(await AsyncStorage.getItem('punch_outbox_v1')).toBe('[1]');
  expect(await AsyncStorage.getItem('company_things')).toBeNull();
});
