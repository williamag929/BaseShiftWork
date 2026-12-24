import axios from 'axios';
import * as SecureStore from 'expo-secure-store';
import { API_BASE_URL } from './api-base';
import { clearDeletionSent } from './deletion-sent';
import { KEYCHAIN, keychainReady, unlockForBackground as unlock } from '@/utils/keychain';

/** What the API answers when a session starts or is renewed. */
export interface SessionTokens {
  accessToken: string;
  accessExpiresAt: string;
  renewalToken: string;
  sessionExpiresAt: string;
}

export type RenewResult = 'renewed' | 'ended' | 'offline';

interface Stored { access: string; renewal: string; renewAt: number }

const KEY = 'account_session';
/** The 30-day token of the older sign-in. Used as it is until it ends: it can't be renewed. */
const OLDER_KEY = 'auth_token';
// The access token lives 15 minutes. Counted with this phone's clock, because it may not agree with the server's.
const RENEW_AFTER_MS = 14 * 60_000;

// The server ends a session that asks too many times with one token, so a slow one isn't asked again right away.
// Having no signal fails at once and doesn't count: the punch must go out as soon as there is some.
const SLOW_MS = 5_000;
const PAUSE_MS = 30_000;

let pausedUntil = 0;
let renewing: Promise<RenewResult> | null = null;

/** Everything a kept punch needs to be sent while the phone is locked. */
export const unlockForBackground = (): Promise<void> => unlock([KEY, OLDER_KEY, 'user_data', 'company_id']);

const read = async (): Promise<Stored | null> => {
  await keychainReady();
  const text = await SecureStore.getItemAsync(KEY, KEYCHAIN);
  return text ? (JSON.parse(text) as Stored) : null;
};

export const save = async (tokens: SessionTokens): Promise<void> => {
  pausedUntil = 0;
  const stored: Stored = { access: tokens.accessToken, renewal: tokens.renewalToken, renewAt: Date.now() + RENEW_AFTER_MS };
  await SecureStore.setItemAsync(KEY, JSON.stringify(stored), KEYCHAIN);
  await SecureStore.deleteItemAsync(OLDER_KEY);
  // A session that still works some minutes after asking for a deletion shows the account is still there.
  await clearDeletionSent({ olderThanMs: 120_000 }).catch(() => {});
};

export const clear = async (): Promise<void> => {
  await SecureStore.deleteItemAsync(KEY, KEYCHAIN);
  await SecureStore.deleteItemAsync(OLDER_KEY);
};

export const isAccountSession = async (): Promise<boolean> => (await read()) !== null;

export const hasSession = async (): Promise<boolean> => (await isAccountSession()) || !!(await SecureStore.getItemAsync(OLDER_KEY));

/** What this phone holds now, fresh or not. */
export const currentToken = async (): Promise<string | null> => (await read())?.access ?? SecureStore.getItemAsync(OLDER_KEY);

export const getAccessToken = async (): Promise<string | null> => {
  const stored = await read();
  if (!stored) return SecureStore.getItemAsync(OLDER_KEY);
  if (Date.now() < stored.renewAt) return stored.access;
  await renew();
  return (await read())?.access ?? null;
};

/** One at a time: everybody who asks meanwhile gets the same answer. */
export const renew = (): Promise<RenewResult> => {
  renewing ??= tryRenew().finally(() => { renewing = null; });
  return renewing;
};

const tryRenew = async (): Promise<RenewResult> => {
  const stored = await read();
  if (!stored) return 'ended';
  const started = Date.now();
  if (started < pausedUntil) return 'offline';
  try {
    const { data } = await axios.post<SessionTokens>(`${API_BASE_URL}/api/auth/renew`, { renewalToken: stored.renewal }, { timeout: 30_000 });
    // The sign-in page of a public Wi-Fi also answers 200.
    if (typeof data?.accessToken !== 'string' || typeof data?.renewalToken !== 'string') return 'offline';
    // Signed out, or signed in as somebody else, while the answer was on its way.
    if ((await read())?.renewal !== stored.renewal) return 'ended';
    await save(data);
    return 'renewed';
  } catch (error: any) {
    if (Date.now() - started >= SLOW_MS) pausedUntil = Date.now() + PAUSE_MS;
    // Only the server can end a session. No signal, or a server that is failing, never does.
    return error?.response?.status === 401 ? 'ended' : 'offline';
  }
};
