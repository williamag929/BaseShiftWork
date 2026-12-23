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
  sentAt?: string;
  /** Kept by the server only if it has to hold the punch for the office. */
  answers?: { kioskQuestionId: number; answerText: string }[];
}

export interface PhonePunchResult {
  eventLogId: string;
  eventType: string;
  eventDate: string;
  locationId?: number;
  geofenceStatus: 'Inside' | 'Outside' | 'Unknown';
  repeated: boolean;
  clockOffsetSeconds?: number;
}

export const phonePunchService = {
  punch(companyId: string, request: PhonePunchRequest): Promise<PhonePunchResult> {
    return apiClient.post<PhonePunchResult>(`/api/companies/${companyId}/phone-punch`, request);
  },
};
