import Constants from 'expo-constants';
import { Platform } from 'react-native';

export const appVersion: string = Constants.expoConfig?.version ?? '0';

/** Sent with every call to the API, so its log shows which versions are in use. */
export const CLIENT_HEADERS = { 'X-Loqzen-App': `mobile/${appVersion} (${Platform.OS})` };
