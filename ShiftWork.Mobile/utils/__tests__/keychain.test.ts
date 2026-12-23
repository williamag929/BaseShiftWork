const mockItems = new Map<string, { value: string; access?: number }>();
const mockPrefs = new Map<string, string>();
jest.mock('expo-secure-store', () => ({
  AFTER_FIRST_UNLOCK_THIS_DEVICE_ONLY: 2,
  getItemAsync: jest.fn(async (k: string) => mockItems.get(k)?.value ?? null),
  // As on iPhone: writing over an item keeps the protection it had.
  setItemAsync: jest.fn(async (k: string, value: string, o?: any) => { mockItems.set(k, { value, access: mockItems.get(k)?.access ?? o?.keychainAccessible }); }),
  deleteItemAsync: jest.fn(async (k: string) => { mockItems.delete(k); }),
}));
jest.mock('@react-native-async-storage/async-storage', () => ({
  getItem: jest.fn(async (k: string) => mockPrefs.get(k) ?? null),
  setItem: jest.fn(async (k: string, v: string) => { mockPrefs.set(k, v); }),
}));

import { Platform } from 'react-native';
import { unlockForBackground } from '../keychain';

beforeEach(() => { mockItems.clear(); mockPrefs.clear(); Platform.OS = 'ios'; });

it('writes what was there again, so it can be read with the phone locked', async () => {
  mockItems.set('session', { value: 's', access: 1 });
  await unlockForBackground(['session', 'company']);
  expect(mockItems.get('session')).toEqual({ value: 's', access: 2 });
  expect(mockItems.size).toBe(1);
});

it('finishes a move that was cut short', async () => {
  mockItems.set('session.moving', { value: 's', access: 2 });
  await unlockForBackground(['session']);
  expect(mockItems.get('session')).toEqual({ value: 's', access: 2 });
});
