import AsyncStorage from '@react-native-async-storage/async-storage';
import type { Link } from './wipe';

const KEY = 'account_deletion_sent';

/** Written before the request leaves: if its answer is lost, the next ended session means the account is gone. */
export const markDeletionSent = (mine: Link[]): Promise<void> => AsyncStorage.setItem(KEY, JSON.stringify({ mine, at: Date.now() }));

const read = async (): Promise<{ mine: Link[]; at: number } | null> => {
  try {
    const text = await AsyncStorage.getItem(KEY);
    return text ? JSON.parse(text) : null;
  } catch {
    return null;
  }
};

export const deletionSent = async (): Promise<Link[] | null> => (await read())?.mine ?? null;

/** With olderThanMs, only a request made that long ago: a younger one may still be on its way. */
export async function clearDeletionSent({ olderThanMs = 0 } = {}): Promise<void> {
  const sent = await read();
  if (sent && Date.now() - sent.at >= olderThanMs) await AsyncStorage.removeItem(KEY);
}
