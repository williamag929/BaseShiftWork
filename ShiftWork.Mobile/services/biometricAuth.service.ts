import * as LocalAuthentication from 'expo-local-authentication';
import * as SecureStore from 'expo-secure-store';

const ENABLED_KEY = 'biometric_enabled';
/** Held a name and an employee number, never a session, so it let people in with nobody signed in. */
const OLD_CREDENTIALS_KEY = 'biometric_credentials';

/** The lock of the app. It protects a session that is already here; it doesn't sign anybody in. */
export const biometricAuthService = {
  isAvailable: async () => (await LocalAuthentication.hasHardwareAsync()) && (await LocalAuthentication.isEnrolledAsync()),
  /** Key of its name in the translations. */
  typeName: async (): Promise<string> => {
    const types = await LocalAuthentication.supportedAuthenticationTypesAsync();
    if (types.includes(LocalAuthentication.AuthenticationType.FACIAL_RECOGNITION)) return 'account.lock.face';
    if (types.includes(LocalAuthentication.AuthenticationType.FINGERPRINT)) return 'account.lock.fingerprint';
    return 'account.lock.phone';
  },
  isEnabled: async () => (await SecureStore.getItemAsync(ENABLED_KEY)) === 'true',
  setEnabled: async (on: boolean) => {
    await SecureStore.deleteItemAsync(OLD_CREDENTIALS_KEY);
    if (on) await SecureStore.setItemAsync(ENABLED_KEY, 'true');
    else await SecureStore.deleteItemAsync(ENABLED_KEY);
  },
  /** Face ID, fingerprint, or the PIN of the phone. */
  authenticate: async (promptMessage: string): Promise<boolean> =>
    (await LocalAuthentication.authenticateAsync({ promptMessage, disableDeviceFallback: false })).success,
};
