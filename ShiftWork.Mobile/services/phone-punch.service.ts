import { apiClient } from './api-client';

export interface PhonePunchRequest {
  eventLogId: string;
  personId: number;
  eventType: 'clockin' | 'clockout';
  eventDate: string;
  locationId?: number;
  geoLocation?: string;
  photoUrl?: string;
  device: string;
}

export interface PhonePunchResult {
  eventLogId: string;
  eventType: string;
  eventDate: string;
  locationId?: number;
  geofenceStatus: 'Inside' | 'Outside' | 'Unknown';
  repeated: boolean;
}

export const phonePunchService = {
  punch(companyId: string, request: PhonePunchRequest): Promise<PhonePunchResult> {
    return apiClient.post<PhonePunchResult>(`/api/companies/${companyId}/phone-punch`, request);
  },
};
