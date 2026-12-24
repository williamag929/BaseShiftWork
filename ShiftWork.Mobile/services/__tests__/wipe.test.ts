const mockForget = jest.fn(async () => {});
const mockKeep = jest.fn(async (_others: (e: any) => boolean) => {});
let mockEntries: any[] = [];
jest.mock('@/store/authStore', () => ({ useAuthStore: { getState: () => ({ forget: mockForget }) } }));
jest.mock('@/services/punch-outbox', () => ({ outbox: { keep: (others: (e: any) => boolean) => mockKeep(others), getSnapshot: () => mockEntries }, photoName: (ref: string) => ref, UNSENT_KEYS: ['punch_outbox_v1', 'punch_outbox_v1_unreadable'] }));
jest.mock('@/services/db', () => ({ dbService: { clear: jest.fn(async () => {}) } }));
jest.mock('@/services/biometricAuth.service', () => ({ biometricAuthService: { setEnabled: jest.fn(async () => {}) } }));
jest.mock('expo-notifications', () => ({ cancelAllScheduledNotificationsAsync: jest.fn(async () => {}), dismissAllNotificationsAsync: jest.fn(async () => {}) }));
const mockDeleted: string[] = [];
let mockFiles: string[] = [];
jest.mock('expo-file-system', () => {
  class File { name: string; constructor(name: string) { this.name = name; } delete() { mockDeleted.push(this.name); } }
  return { Paths: { document: 'doc', cache: 'cache' }, File, Directory: class { mockWhere: string; constructor(mockPath: string) { this.mockWhere = mockPath; } list() { return this.mockWhere === 'doc' ? mockFiles.map((n) => new File(n)) : []; } } };
});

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

it('on a lost answer keeps every punch still to be sent, theirs too', async () => {
  mockKeep.mockClear();
  await wipeDevice([{ companyId: 'A', personId: 3 }], { keepPending: true });
  const stays = mockKeep.mock.calls[0][0];
  expect(stays({ companyId: 'A', personId: 3, status: 'pending' })).toBe(true);
  expect(stays({ companyId: 'A', personId: 3, status: 'failed' })).toBe(false);
});

it('looks for the photos to keep after the kept punches are loaded', async () => {
  // As after a restart: nothing is in memory until the outbox is read.
  mockEntries = [];
  mockFiles = ['punch-theirs.jpg', 'punch-mine.jpg'];
  mockKeep.mockImplementationOnce(async () => { mockEntries = [{ companyId: 'A', personId: 4, status: 'pending', photoUri: 'punch-theirs.jpg' }]; });
  mockDeleted.length = 0;
  await wipeDevice([{ companyId: 'A', personId: 3 }]);
  expect(mockDeleted).toEqual(['punch-mine.jpg']);
});

it('deletes no punch photo when the kept punches cannot be read', async () => {
  mockFiles = ['punch-theirs.jpg'];
  mockKeep.mockRejectedValueOnce(new Error('unreadable'));
  mockDeleted.length = 0;
  await wipeDevice([]);
  expect(mockDeleted).toEqual([]);
});
