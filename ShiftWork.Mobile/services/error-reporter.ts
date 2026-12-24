import AsyncStorage from '@react-native-async-storage/async-storage';
import * as Device from 'expo-device';
import { Platform } from 'react-native';
import { API_BASE_URL } from './api-base';
import { appVersion, CLIENT_HEADERS } from './client-info';
import { currentToken } from './session';
import { useAuthStore } from '@/store/authStore';
import { scrub } from '@/utils/scrub';

// Errors of the app, told to our own server. Nothing here may throw, wait on the screen or report itself.
// A crash of the native code ends the process before any of this runs, so it is not reported.

const KEY = 'error_reports_v1';
const KEPT = 20;
const FATAL_WAIT_MS = 1_000;

interface Report { message: string; stack: string; screen: string; fatal: boolean }

let enabled = false;
let screen = '';
let writing: Promise<unknown> = Promise.resolve();
let flushing: Promise<void> | null = null;

export const setReportScreen = (name: string) => { screen = name; };

/** No signal and refusals are how the app normally works, not errors of it. */
function expected(error: any): boolean {
  if (!error) return true;
  if (typeof error.statusCode === 'number' && error.statusCode < 500) return true;
  if (error.isAxiosError && !(error.response?.status >= 500)) return true;
  return error.name === 'AbortError' || /network request failed|network error|failed to fetch|timeout|aborted/i.test(String(error.message));
}

const load = async (): Promise<Report[]> => {
  try {
    const list = JSON.parse((await AsyncStorage.getItem(KEY)) ?? '[]');
    return Array.isArray(list) ? list : [];
  } catch {
    return [];
  }
};

/** One write at a time, so two errors at once don't overwrite each other. */
const change = (next: (list: Report[]) => Report[]): Promise<unknown> => {
  writing = writing.then(async () => AsyncStorage.setItem(KEY, JSON.stringify(next(await load())))).catch(() => undefined);
  return writing;
};

export async function reportError(error: unknown, fatal: boolean): Promise<void> {
  try {
    if (!enabled || expected(error)) return;
    const e = error as { name?: string; message?: string; stack?: string };
    const report: Report = {
      message: scrub(`${e.name ?? 'Error'}: ${e.message ?? String(error)}`.slice(0, 1_000)).slice(0, 500),
      stack: scrub((e.stack ?? '').slice(0, 8_000)).slice(0, 4_000),
      screen,
      fatal,
    };
    // A screen that fails on every drawing is one report, not twenty.
    await change((list) => (list.some((r) => r.message === report.message && r.stack === report.stack) ? list : [...list, report].slice(-KEPT)));
    void flushReports();
  } catch { /* reporting an error must not make another */ }
}

/** Sends what is kept: at start, after each new one, and when the signal returns. */
export function flushReports(): Promise<void> {
  flushing ??= send().catch(() => undefined).finally(() => { flushing = null; });
  return flushing;
}

async function send(): Promise<void> {
  await writing;
  const list = await load();
  if (!enabled || !list.length) return;
  const token = await currentToken().catch(() => null);
  const { companyId, personId } = useAuthStore.getState();
  for (const report of list) {
    const answer = await fetch(`${API_BASE_URL}/api/error-reports`, {
      method: 'POST',
      // The token only shows which company it is. It is never renewed for this.
      headers: { 'Content-Type': 'application/json', ...CLIENT_HEADERS, ...(token ? { Authorization: `Bearer ${token}` } : {}) },
      body: JSON.stringify({
        app: 'mobile', appVersion, platform: Platform.OS, osVersion: String(Device.osVersion ?? Platform.Version ?? ''), deviceModel: Device.modelName ?? '',
        companyId: token && personId ? companyId : null, ...report,
      }),
    });
    // Busy or failing: later. Anything else it will never take, so it goes.
    if (answer.status >= 500 || answer.status === 429) return;
    await change((now) => now.filter((r) => r.message !== report.message || r.stack !== report.stack));
  }
}

/** Once, when the app loads. The handler that was there still gets every error. */
export function installErrorReporting(on: boolean = !__DEV__, again = false): void {
  if (enabled && !again) return;
  enabled = on;
  if (!on) return;
  try {
    const utils = (global as any).ErrorUtils;
    const previous = utils?.getGlobalHandler?.();
    utils?.setGlobalHandler?.((error: unknown, fatal?: boolean) => {
      const kept = reportError(error, !!fatal);
      if (!fatal) return previous?.(error, fatal);
      // The previous handler closes the app: the report is written down first, without waiting for long.
      void Promise.race([kept, new Promise((done) => setTimeout(done, FATAL_WAIT_MS))]).finally(() => previous?.(error, fatal));
    });
    (global as any).HermesInternal?.enablePromiseRejectionTracker?.({ allRejections: true, onUnhandled: (_: number, error: unknown) => { void reportError(error, false); } });
    if (Platform.OS === 'web') globalThis.addEventListener?.('unhandledrejection', (event: any) => { void reportError(event.reason, false); });
  } catch { /* without the hooks the boundary still reports */ }
}
