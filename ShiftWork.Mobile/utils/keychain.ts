import AsyncStorage from '@react-native-async-storage/async-storage';
import * as SecureStore from 'expo-secure-store';
import { Platform } from 'react-native';

/** Readable while the phone is locked, once it was unlocked since starting: kept punches are sent from there. */
export const KEYCHAIN: SecureStore.SecureStoreOptions = { keychainAccessible: SecureStore.AFTER_FIRST_UNLOCK_THIS_DEVICE_ONLY };

const DONE = 'keychain_after_first_unlock';
let moving: Promise<void> = Promise.resolve();

/** Readers wait for this, so nobody looks between the old item going and the new one arriving. */
export const keychainReady = (): Promise<void> => moving;

/** iPhone only: what was stored before keeps its old protection until it is written again from nothing. */
export function unlockForBackground(keys: string[]): Promise<void> {
  if (Platform.OS !== 'ios') return moving;
  moving = (async () => {
    if (await AsyncStorage.getItem(DONE)) return;
    for (const key of keys) {
      const spare = `${key}.moving`;
      const value = (await SecureStore.getItemAsync(key)) ?? (await SecureStore.getItemAsync(spare));
      if (value === null) continue;
      await SecureStore.setItemAsync(spare, value, KEYCHAIN);
      await SecureStore.deleteItemAsync(key);
      await SecureStore.setItemAsync(key, value, KEYCHAIN);
      await SecureStore.deleteItemAsync(spare);
    }
    await AsyncStorage.setItem(DONE, '1');
  })().catch(() => undefined);
  return moving;
}
