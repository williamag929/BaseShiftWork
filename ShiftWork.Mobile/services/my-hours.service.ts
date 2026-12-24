import AsyncStorage from '@react-native-async-storage/async-storage';
import { apiClient } from './api-client';
import type { MyHours } from '@/types/myHours';

const PREFIX = 'myHours:';

/** savedAt is set only when these are the last known hours and not the server's answer of now. */
export interface MyHoursAnswer {
  hours: MyHours; savedAt: string | null;
  /** The server was reached and failed, which is not being without a connection. */
  serverFailed?: boolean;
}

export async function readMyHours(companyId: string, personId: number): Promise<MyHoursAnswer> {
  const key = `${PREFIX}${companyId}:${personId}`;
  try {
    const hours = await apiClient.get<MyHours>(`/api/companies/${companyId}/my-hours`);
    await AsyncStorage.setItem(key, JSON.stringify({ hours, savedAt: new Date().toISOString() })).catch(() => {});
    return { hours, savedAt: null };
  } catch (error: any) {
    // A refusal is an answer: old hours are shown only when the server couldn't give one.
    const unreachable = !(error?.statusCode > 0 && error.statusCode < 500);
    const kept = unreachable ? await AsyncStorage.getItem(key).catch(() => null) : null;
    if (!kept) throw error;
    return { ...JSON.parse(kept), serverFailed: error?.statusCode >= 500 };
  }
}

export async function forgetMyHours(): Promise<void> {
  const keys = (await AsyncStorage.getAllKeys()) ?? [];
  const mine = keys.filter((k) => k.startsWith(PREFIX));
  if (mine.length) await AsyncStorage.multiRemove(mine);
}
