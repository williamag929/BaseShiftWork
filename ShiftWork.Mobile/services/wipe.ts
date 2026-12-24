import AsyncStorage from '@react-native-async-storage/async-storage';
import * as Notifications from 'expo-notifications';
import { Directory, File, Paths } from 'expo-file-system';
import { Platform } from 'react-native';
import { biometricAuthService } from './biometricAuth.service';
import { dbService } from './db';
import { outbox, photoName, UNSENT_KEYS } from './punch-outbox';
import { useAuthStore } from '@/store/authStore';

export interface Link { companyId: string; personId: number }

/**
 * After the account is deleted: nothing of the person stays on the phone. On a shared phone, punches somebody else
 * still has to send stay, with their photos.
 */
export async function wipeDevice(mine: Link[]): Promise<void> {
  const stays = (entry: { companyId: string; personId: number; status: string }) =>
    entry.status === 'pending' && !mine.some((m) => m.companyId === entry.companyId && m.personId === entry.personId);
  const photos = new Set(outbox.getSnapshot().filter(stays).flatMap((e) => (e.photoUri ? [photoName(e.photoUri)] : [])));

  // Each on its own: one that fails must not leave the rest on the phone.
  const step = async (work: () => unknown) => {
    try { await work(); } catch { /* the next one still runs */ }
  };
  await step(() => biometricAuthService.setEnabled(false));
  await step(() => outbox.keep(stays));
  // Everything else. The unsent ones are never off the phone, not even for a moment.
  await step(async () => AsyncStorage.multiRemove((await AsyncStorage.getAllKeys()).filter((key) => !UNSENT_KEYS.includes(key))));
  await step(() => dbService.clear());
  if (Platform.OS !== 'web') {
    await step(() => Notifications.cancelAllScheduledNotificationsAsync());
    await step(() => Notifications.dismissAllNotificationsAsync());
    // The cache holds what the camera and the picker wrote.
    await step(() => { for (const item of new Directory(Paths.cache).list()) item.delete(); });
    await step(() => {
      for (const item of new Directory(Paths.document).list())
        if (item instanceof File && /^punch-.*\.jpg$/.test(item.name) && !photos.has(item.name)) item.delete();
    });
  }
  // Last: it is what makes the screens forget who was here.
  await useAuthStore.getState().forget();
}
