import { apiClient } from './api-client';
import type { LocationDto, NfcPunchRequest, NfcPunchResult, NfcTagLink } from '../types/api';

export const nfcPunchService = {
  punch(companyId: string, request: NfcPunchRequest): Promise<NfcPunchResult> {
    return apiClient.post<NfcPunchResult>(`/api/companies/${companyId}/nfc-punch`, request);
  },

  /** Managers only (locations.update); others get a 403. */
  getTagLinks(companyId: string): Promise<NfcTagLink[]> {
    return apiClient.get<NfcTagLink[]>(`/api/companies/${companyId}/locations/nfc-tags`, {
      params: { noCacheBust: true },
    });
  },

  /** The site's tag key, made only if it has none. */
  createTagLink(companyId: string, locationId: number): Promise<LocationDto> {
    return apiClient.post<LocationDto>(`/api/companies/${companyId}/locations/${locationId}/nfc-tag`);
  },

  /** A new key: the tag already in place stops working. */
  replaceTagLink(companyId: string, locationId: number): Promise<LocationDto> {
    return apiClient.post<LocationDto>(`/api/companies/${companyId}/locations/${locationId}/nfc-tag/regenerate`);
  },
};
