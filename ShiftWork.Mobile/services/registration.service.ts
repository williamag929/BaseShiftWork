import { apiClient } from './api-client';

export interface SandboxStatusResponse {
  hasSandboxData: boolean;
  sandboxPersonCount: number;
  sandboxAreaCount: number;
  sandboxLocationCount: number;
}

export const registrationService = {
  async getSandboxStatus(companyId: string): Promise<SandboxStatusResponse> {
    return apiClient.get<SandboxStatusResponse>(`/api/companies/${companyId}/sandbox/status`);
  },

  async hideSandboxData(companyId: string): Promise<void> {
    return apiClient.post<void>(`/api/companies/${companyId}/sandbox/hide`, { entityTypes: ['All'] });
  },

  async resetSandboxData(companyId: string): Promise<void> {
    return apiClient.post<void>(`/api/companies/${companyId}/sandbox/reset`, {});
  },

  async deleteSandboxData(companyId: string): Promise<void> {
    return apiClient.post<void>(`/api/companies/${companyId}/sandbox/delete`, {});
  },

  // Plan purchases go through the web Plan & Billing page (Stripe Checkout); see app/(tabs)/upgrade.tsx.
};
