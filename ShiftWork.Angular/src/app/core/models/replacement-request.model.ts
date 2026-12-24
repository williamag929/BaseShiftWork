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
  /** "cannot": their role does not let them answer from the phone. */
  answer: 'waiting' | 'accepted' | 'declined' | 'asked' | 'changed' | 'closed' | 'cannot';
  /** The rules a yes runs into, which is why it waits for a manager. */
  why?: ShiftConflict[];
}

export interface ShiftConflict {
  code: string;
  blocking: boolean;
  hours?: number | null;
  limit?: number | null;
  name?: string | null;
  date?: string | null;
}

export interface CannotAnswer {
  personId: number;
  name: string;
  reason: 'no_permission' | 'no_app';
}

export interface ShiftOffers {
  requestId: number | null;
  status: string | null;
  offers: ShiftOfferAnswer[];
  /** The shift has started, so what would be given is what is left of it. */
  isRest?: boolean;
}

export interface NotifyReplacementResult {
  offered: number;
  succeeded: number;
  failed: number;
  cannotAnswer?: CannotAnswer[];
}

export interface NotifyReplacementDto {
  personIds: number[];
  channel?: 'push' | 'sms' | 'email';
}
