import Constants from 'expo-constants';

/** The API address. On a phone in development, localhost becomes the computer that runs Expo. */
const resolve = (): string => {
  const base = process.env.EXPO_PUBLIC_API_URL || 'http://localhost:5182';
  if (!/^(https?:\/\/)?(0\.0\.0\.0|localhost)(:\d+)?/i.test(base)) return base;
  const hostUri: string | undefined =
    (Constants as any)?.expoConfig?.hostUri ||
    (Constants as any)?.manifest?.hostUri ||
    (Constants as any)?.manifest2?.extra?.expoClient?.hostUri;
  const host = hostUri?.split(':')[0] ?? '';
  if (!/^\d+\.\d+\.\d+\.\d+$/.test(host)) return base;
  const port = base.match(/:(\d+)(\/|$)/)?.[1];
  return `${base.startsWith('https') ? 'https' : 'http'}://${host}${port ? `:${port}` : ''}`;
};

export const API_BASE_URL = resolve();
