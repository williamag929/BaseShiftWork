import { apiClient } from './api-client';
import type { LocationDto } from '../types/api';

export interface NewSite {
  name: string;
  address: string;
  city: string;
  state: string;
  zipCode: string;
  country: string;
  /** Null for a site nobody has the point of yet: its punches are not checked by place. */
  geoCoordinates: { latitude: number; longitude: number } | null;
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

  /** The whole site goes back: the server replaces it, and wants every text field, even empty. */
  async setPlace(companyId: string, locationId: number, geoCoordinates: { latitude: number; longitude: number }): Promise<void> {
    const site = await this.getLocationById(companyId, locationId);
    const whole = Object.fromEntries(Object.entries(site).map(([key, value]) => [key, value === null && key !== 'nfcTagKey' && key !== 'nfcLastTappedAt' ? '' : value]));
    await apiClient.put(`/api/companies/${companyId}/locations/${locationId}`, { ...whole, geoCoordinates });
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
