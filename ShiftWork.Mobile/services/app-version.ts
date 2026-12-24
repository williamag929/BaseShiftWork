import { Platform } from 'react-native';
import { API_BASE_URL } from './api-base';
import { appVersion, CLIENT_HEADERS } from './client-info';

export type VersionState = 'ok' | 'update' | 'required';
export interface VersionCheck { state: VersionState; latest?: string; storeUrl?: string }

const WAIT_MS = 8_000;
const VERSION = /^\d+(\.\d+){0,3}$/;

/** By numbers: 1.10 is newer than 1.9. */
export function compareVersions(a: string, b: string): number {
  const [x, y] = [a, b].map((v) => v.split('.').map(Number));
  for (let i = 0; i < Math.max(x.length, y.length); i++) {
    const difference = (x[i] ?? 0) - (y[i] ?? 0);
    if (difference) return Math.sign(difference);
  }
  return 0;
}

/** Anything that goes wrong reads as "ok": not knowing must never stop anybody from working. */
export async function checkAppVersion(): Promise<VersionCheck> {
  const abort = new AbortController();
  const timer = setTimeout(() => abort.abort(), WAIT_MS);
  try {
    const answer = await fetch(`${API_BASE_URL}/api/app-versions?app=mobile&platform=${Platform.OS}`, { headers: { ...CLIENT_HEADERS, 'Cache-Control': 'no-cache' }, cache: 'no-store', signal: abort.signal });
    if (!answer.ok) return { state: 'ok' };
    const body = await answer.json();
    const older = (limit: unknown) => typeof limit === 'string' && VERSION.test(limit) && VERSION.test(appVersion) && compareVersions(appVersion, limit) < 0;
    const storeUrl = typeof body?.storeUrl === 'string' && body.storeUrl.startsWith('https://') ? body.storeUrl : undefined;
    if (older(body?.minimum)) return { state: 'required', storeUrl };
    if (older(body?.latest)) return { state: 'update', latest: body.latest, storeUrl };
    return { state: 'ok' };
  } catch {
    return { state: 'ok' };
  } finally {
    clearTimeout(timer);
  }
}
