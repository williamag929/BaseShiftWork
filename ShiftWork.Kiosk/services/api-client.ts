import axios from 'axios';
import { logger } from '@/utils/logger';
import { useDeviceStore } from '@/store/deviceStore';

const API_BASE_URL = process.env.EXPO_PUBLIC_API_URL ?? 'http://localhost:5182';

// The kiosk app has no user session: an activated tablet identifies itself with its own key.
export const KEY_HEADER = 'X-Kiosk-Key';

const apiClient = axios.create({
  baseURL: API_BASE_URL,
  timeout: 15_000,
  headers: { 'Content-Type': 'application/json' },
});

apiClient.interceptors.request.use((config) => {
  const { deviceKey } = useDeviceStore.getState();
  if (deviceKey && !config.headers.has(KEY_HEADER)) config.headers.set(KEY_HEADER, deviceKey);
  return config;
});

apiClient.interceptors.response.use(
  (response) => {
    const { keyProblem, keyAccepted } = useDeviceStore.getState();
    const { url = '', headers } = response.config;
    // An activation is not proof that the key the tablet holds works.
    if (keyProblem && url.startsWith('/api/kiosk/') && !url.endsWith('/activate') &&
      (keyProblem === 'required' || headers.has(KEY_HEADER))) keyAccepted();
    return response;
  },
  (error) => {
    const code = error.response?.data?.code;
    if (code === 'kiosk_key_refused') useDeviceStore.getState().reportKeyProblem('refused');
    if (code === 'kiosk_activation_required') useDeviceStore.getState().reportKeyProblem('required');
    if (error.response) {
      logger.error('[Kiosk API] Error', error.response.status, error.config?.url);
    } else {
      logger.error('[Kiosk API] Network error', error.message);
    }
    return Promise.reject(error);
  }
);

export default apiClient;
