import * as Device from 'expo-device';
import { apiClient } from './api-client';
import type { SessionTokens } from './session';

export interface MyCompany { companyId: string; name: string; roles: string[]; personId: number | null }
export interface Me {
  accountId: string; email: string; emailVerified: boolean; displayName: string; language: string | null;
  secondStepOn: boolean; secondStepRequired: boolean; companies: MyCompany[];
}
export interface SignUp {
  email: string; displayName: string; companyName: string; companyEmail: string; timeZone: string; language: string;
  /** Whoever creates the company from the phone also gets an employee record, which this app works from. */
  ownerIsEmployee: boolean;
}
export interface SecondStepNeeded { secondStep: true; ticket: string }
export interface DeletionPreview {
  secondStepOn: boolean; companies: string[]; closingCompanies: string[];
  blockers: { code: 'clocked_in' | 'only_admin'; companyName: string }[];
  /** The employee records that would be erased, when there is more than one. */
  records?: { name: string; companyName: string }[];
}
export interface AccountDevice { sessionId: string; client: string; device: string | null; createdAt: string; lastUsedAt: string; current: boolean }

const device = () => Device.modelName ?? Device.deviceName ?? null;

/** Loqzen's own accounts: api/auth. */
export const accountService = {
  signUp: (request: SignUp) => apiClient.post<void>('/api/auth/sign-up', request),
  signIn: (email: string, password: string) =>
    apiClient.post<SessionTokens | SecondStepNeeded>('/api/auth/sign-in', { email, password, client: 'phone', device: device() }),
  signInCode: (ticket: string, code: string) => apiClient.post<SessionTokens>('/api/auth/sign-in/code', { ticket, code }),
  signOut: () => apiClient.post<void>('/api/auth/sign-out'),
  me: () => apiClient.get<Me>('/api/auth/me'),
  forgotPassword: (email: string) => apiClient.post<void>('/api/auth/password/forgot', { email }),
  changePassword: (current: string, password: string) => apiClient.post<void>('/api/auth/password/change', { current, password }),
  resendVerification: (email: string) => apiClient.post<void>('/api/auth/email/resend', { email }),
  devices: () => apiClient.get<AccountDevice[]>('/api/auth/sessions'),
  endDevice: (sessionId: string) => apiClient.delete<void>(`/api/auth/sessions/${sessionId}`),
  endOtherDevices: () => apiClient.delete<void>('/api/auth/sessions'),
  startSecondStep: (password: string) => apiClient.post<{ secret: string; uri: string }>('/api/auth/second-step/start', { password }),
  confirmSecondStep: (code: string) => apiClient.post<{ codes: string[] }>('/api/auth/second-step/confirm', { code }),
  disableSecondStep: (password: string, code: string) => apiClient.post<void>('/api/auth/second-step/disable', { password, code }),
  deletionPreview: () => apiClient.get<DeletionPreview>('/api/auth/account/deletion'),
  deleteAccount: (password: string, code?: string) => apiClient.post<void>('/api/auth/account/delete', { password, code }),
};
