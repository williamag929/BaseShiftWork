import { apiClient } from './api-client';

/** The signed-in person's own record. No person id: the server takes it from the session. */
export interface MyProfile {
  name: string;
  email: string;
  phoneNumber: string | null;
  preferredLanguage: string | null;
  photoUrl: string | null;
  employeeNumber: string | null;
  /** The name is the company's payroll record; only who may edit people changes it. */
  canEditName?: boolean;
}
export type MyProfileChanges = Partial<Pick<MyProfile, 'name' | 'phoneNumber' | 'preferredLanguage' | 'photoUrl'>>;

const url = (companyId: string) => `/api/companies/${companyId}/my-profile`;

export const myProfileService = {
  // Fresh each time: a cached copy would show what was there before saving.
  get: (companyId: string) => apiClient.get<MyProfile>(url(companyId), { params: { noCacheBust: true } }),
  update: (companyId: string, changes: MyProfileChanges) => apiClient.patch<MyProfile>(url(companyId), changes),
};
