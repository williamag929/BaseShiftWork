import apiClient, { KEY_HEADER } from './api-client';
import type {
  KioskActivation,
  KioskConfig,
  KioskEmployee,
  KioskQuestion,
  KioskClockRequest,
  KioskClockResponse,
  KioskLocation,
} from '@/types';

export const kioskService = {
  async getEmployees(companyId: string): Promise<KioskEmployee[]> {
    const { data } = await apiClient.get<KioskEmployee[]>(
      `/api/kiosk/${companyId}/employees`
    );
    return data;
  },

  async getQuestions(companyId: string): Promise<KioskQuestion[]> {
    const { data } = await apiClient.get<KioskQuestion[]>(
      `/api/kiosk/${companyId}/questions`
    );
    return data;
  },

  /** `deviceKey` is for a tablet that has its key but no site yet. */
  async getLocations(companyId: string, deviceKey?: string): Promise<KioskLocation[]> {
    const { data } = await apiClient.get<KioskLocation[]>(
      `/api/kiosk/${companyId}/locations`,
      deviceKey ? { headers: { [KEY_HEADER]: deviceKey } } : undefined
    );
    return data;
  },

  /** Exchanges a one-time code from the web for this tablet's key. */
  async activate(code: string, expectedCompanyId?: string): Promise<KioskActivation> {
    const { data } = await apiClient.post<KioskActivation>('/api/kiosk/activate', {
      code,
      expectedCompanyId,
    });
    return data;
  },

  /** Company default UI language ("en"/"es") for seeding the kiosk locale. */
  async getDefaultLanguage(companyId: string): Promise<string> {
    const { data } = await apiClient.get<{ defaultLanguage: string }>(
      `/api/kiosk/${companyId}/language`
    );
    return data.defaultLanguage;
  },

  /** Per-site PIN/photo switches for the enrolled location. */
  async getConfig(companyId: string, locationId: number): Promise<KioskConfig> {
    const { data } = await apiClient.get<KioskConfig>(
      `/api/kiosk/${companyId}/config`,
      { params: { locationId } }
    );
    return data;
  },

  /** Uploads a punch photo and returns its stored URL. */
  async uploadPhoto(companyId: string, uri: string): Promise<string> {
    const form = new FormData();
    form.append('file', { uri, name: 'punch.jpg', type: 'image/jpeg' } as unknown as Blob);
    const { data } = await apiClient.post<{ url: string }>(
      `/api/kiosk/${companyId}/photo`,
      form,
      { headers: { 'Content-Type': 'multipart/form-data' }, timeout: 30_000 }
    );
    return data.url;
  },

  async verifyPin(companyId: string, personId: number, pin: string): Promise<boolean> {
    // Short timeout: with no connection the PIN screen must fail fast, not spin for 15 s.
    // Company-scoped route: the API only checks people of this company and rate-limits guesses.
    const { data } = await apiClient.post<{ verified: boolean }>(
      `/api/companies/${companyId}/people/${personId}/verify-pin`,
      { pin },
      { timeout: 5_000 }
    );
    return data.verified;
  },

  /** Asked with the tablet's own key; the server checks the password the company set. */
  async openAdmin(companyId: string, password: string): Promise<{ verified: boolean; reason?: string | null }> {
    const { data } = await apiClient.post<{ verified: boolean; reason?: string | null }>(
      `/api/kiosk/${companyId}/tablet-admin`,
      { password }
    );
    return data;
  },

  async clock(
    companyId: string,
    request: KioskClockRequest
  ): Promise<KioskClockResponse> {
    const { data } = await apiClient.post<KioskClockResponse>(
      `/api/kiosk/${companyId}/clock`,
      request
    );
    return data;
  },
};
