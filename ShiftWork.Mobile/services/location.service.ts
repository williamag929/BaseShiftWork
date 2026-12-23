import { apiClient } from './api-client';
import type { LocationDto } from '../types/api';

export interface NewSite {
  name: string;
  address: string;
  city: string;
  state: string;
  zipCode: string;
  country: string;
  geoCoordinates: { latitude: number; longitude: number };
  ratioMax: number;
  timeZone: string;
  requireNfc: boolean;
}

export const locationService = {
  /** The same body the web sends: the server wants every text field, even empty. */
  async createLocation(companyId: string, site: NewSite): Promise<LocationDto> {
    return apiClient.post<LocationDto>(`/api/companies/${companyId}/locations`, {
      ...site, companyId, status: 'Active', requirePin: true, requirePhoto: true,
      email: '', phoneNumber: '', externalCode: '', region: '', street: '', building: '', floor: '', department: '',
    });
  },

  /**
   * Get all locations for a company
   */
  async getLocations(companyId: string): Promise<LocationDto[]> {
    return apiClient.get<LocationDto[]>(`/api/companies/${companyId}/locations`);
  },

  /**
   * Get location by ID
   */
  async getLocationById(companyId: string, locationId: number): Promise<LocationDto> {
    return apiClient.get<LocationDto>(`/api/companies/${companyId}/locations/${locationId}`);
  },
};
