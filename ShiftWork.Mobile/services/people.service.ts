import { apiClient } from './api-client';
import type { PersonDto } from '../types/api';

export interface UpdatePersonDto {
  name?: string;
  email?: string;
  phoneNumber?: string;
  photoUrl?: string;
  pin?: string;
  currentPin?: string; // For PIN verification
  preferredLanguage?: string;
}

export interface ChangePasswordDto {
  currentPassword: string;
  newPassword: string;
  confirmPassword: string;
}

export interface PersonRow {
  personId: number;
  name: string;
  email: string;
  phoneNumber?: string | null;
  status?: string;
}
export interface Role { roleId: number; name: string; permissions?: string[] }
export type InviteStatus = 'None' | 'Pending' | 'Active';

class PeopleService {
  async addPerson(companyId: string, person: { name: string; email: string; phoneNumber: string | null }, sharedPhone = false): Promise<PersonRow> {
    const url = `/api/companies/${companyId}/people`;
    const body = { ...person, companyId, status: 'Active' };
    return sharedPhone ? apiClient.post<PersonRow>(url, body, { params: { allowSharedPhone: true } }) : apiClient.post<PersonRow>(url, body);
  }

  async sendInvite(companyId: string, personId: number, roleIds: number[]): Promise<void> {
    await apiClient.post(`/api/companies/${companyId}/people/${personId}/send-invite`, { roleIds });
  }

  async getInviteStatus(companyId: string, personId: number): Promise<{ status: InviteStatus }> {
    return apiClient.get(`/api/companies/${companyId}/people/${personId}/invite-status`, { params: { noCacheBust: true } });
  }

  async getRoles(companyId: string): Promise<Role[]> {
    return apiClient.get<Role[]>(`/api/companies/${companyId}/roles`);
  }

  async getPeople(companyId: string): Promise<PersonDto[]> {
    return apiClient.get<PersonDto[]>(`/api/companies/${companyId}/people`, { params: { pageSize: 1000 } });
  }

  /**
   * Get person details by ID
   */
  async getPersonById(companyId: string, personId: number): Promise<PersonDto> {
    return apiClient.get<PersonDto>(
      `/api/companies/${companyId}/people/${personId}`,
      { params: { noCacheBust: true } }
    );
  }

  /**
   * Update person details
   */
  async updatePerson(
    companyId: string,
    personId: number,
    data: UpdatePersonDto
  ): Promise<PersonDto> {
    return apiClient.put<PersonDto>(
      `/api/companies/${companyId}/people/${personId}`,
      data
    );
  }

  /**
   * Update person PIN (for kiosk access)
   */
  async updatePin(
    companyId: string,
    personId: number,
    currentPin: string,
    newPin: string
  ): Promise<void> {
    return apiClient.put<void>(
      `/api/companies/${companyId}/people/${personId}/pin`,
      { currentPin, newPin }
    );
  }

  /**
   * Verify person PIN
   */
  async verifyPin(
    companyId: string,
    personId: number,
    pin: string
  ): Promise<boolean> {
    try {
      const response = await apiClient.post<{ verified: boolean }>(
        `/api/companies/${companyId}/people/${personId}/verify-pin`,
        { pin }
      );
      return response.verified;
    } catch {
      return false;
    }
  }

  /**
   * Get person status
   */
  async getPersonStatus(companyId: string, personId: number): Promise<string> {
    return apiClient.get<string>(
      `/api/companies/${companyId}/people/${personId}/status`
    );
  }

  /**
   * Upload person photo
   */
  async uploadPersonPhoto(
    companyId: string,
    personId: number,
    photoUrl: string
  ): Promise<PersonDto> {
    return apiClient.patch<PersonDto>(
      `/api/companies/${companyId}/people/${personId}`,
      { photoUrl }
    );
  }

  /**
   * Partial update person (only specified fields)
   */
  async partialUpdatePerson(
    companyId: string,
    personId: number,
    updates: Partial<UpdatePersonDto>
  ): Promise<PersonDto> {
    return apiClient.patch<PersonDto>(
      `/api/companies/${companyId}/people/${personId}`,
      updates
    );
  }
}

export const peopleService = new PeopleService();
