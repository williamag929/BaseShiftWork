import Constants from 'expo-constants';
import { Platform } from 'react-native';

export const appVersion: string = Constants.expoConfig?.version ?? '0';

/** Sent with every call to the API, so its log shows which versions are in use. */
export const CLIENT_HEADERS = { 'X-Loqzen-App': `kiosk/${appVersion} (${Platform.OS})` };

export const API_BASE_URL = process.env.EXPO_PUBLIC_API_URL ?? 'http://localhost:5182';
