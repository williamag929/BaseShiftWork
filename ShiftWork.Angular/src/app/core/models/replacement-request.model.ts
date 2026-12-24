export interface ReplacementRequest {
  requestId: number;
  shiftId: number;
  companyId?: string;
  initiatedBy?: number;
  status: string; // Open, Accepted, Cancelled
  createdAt: string;
  acceptedBy?: number;
  acceptedAt?: string;
  notes?: string;
}

export interface CreateReplacementRequest {
  shiftId: number;
  notes?: string;
}

export interface ShiftOfferAnswer {
  personId: number;
  name: string;
  answer: 'waiting' | 'accepted' | 'declined' | 'asked' | 'changed' | 'closed';
}

export interface ShiftOffers {
  requestId: number | null;
  status: string | null;
  offers: ShiftOfferAnswer[];
}

export interface NotifyReplacementResult {
  offered: number;
  succeeded: number;
  failed: number;
}

export interface NotifyReplacementDto {
  personIds: number[];
  channel?: 'push' | 'sms' | 'email';
}
