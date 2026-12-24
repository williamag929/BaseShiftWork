import { apiClient } from './api-client';
import type { Conflict } from './planning.service';

/** An offer this person can still answer. Times are the wall clock of the site. */
export interface ShiftOffer {
  offerId: number;
  start: string;
  end: string;
  locationName?: string | null;
  isRest: boolean;
  weekHours: number;
  needsManager: boolean;
  version: string;
}

export interface ShiftOfferAnswer {
  personId: number;
  name: string;
  /** "cannot": their role does not let them answer from the phone. */
  answer: 'waiting' | 'accepted' | 'declined' | 'asked' | 'changed' | 'closed' | 'cannot';
  /** The rules a yes runs into, which is why it waits for a manager. */
  why?: Conflict[];
}
export interface CannotAnswer { personId: number; name: string; reason: 'no_permission' | 'no_app' }
/** A yes that waits for a manager. Times are the wall clock of the site, of what would be given. */
export interface WaitingOffer {
  shiftId: number;
  requestId: number;
  personId: number;
  name: string;
  start: string;
  end: string;
  isRest: boolean;
  locationName?: string | null;
  holderName?: string | null;
  why: Conflict[];
  version: string;
}
export interface ShiftOffers { requestId: number | null; status: string | null; offers: ShiftOfferAnswer[] }

const base = (companyId: string) => `/api/companies/${companyId}`;

export const shiftOfferService = {
  mine(companyId: string) {
    return apiClient.get<ShiftOffer[]>(`${base(companyId)}/shift-offers`);
  },

  accept(companyId: string, offer: ShiftOffer) {
    return apiClient.post<{ status: 'accepted' | 'needs_manager' }>(`${base(companyId)}/shift-offers/${offer.offerId}/accept`, { version: offer.version });
  },

  decline(companyId: string, offerId: number) {
    return apiClient.post(`${base(companyId)}/shift-offers/${offerId}/decline`, {});
  },

  /** Who was asked about this shift and what each one said. */
  forShift(companyId: string, shiftId: number) {
    return apiClient.get<ShiftOffers>(`${base(companyId)}/replacement-requests/shift/${shiftId}/offers`);
  },

  async offer(companyId: string, shiftId: number, personIds: number[]) {
    const { requestId } = await apiClient.post<{ requestId: number }>(`${base(companyId)}/replacement-requests`, { shiftId });
    return apiClient.post<{ offered: number; cannotAnswer?: CannotAnswer[] }>(`${base(companyId)}/replacement-requests/${requestId}/notify`, { personIds, channel: 'push' });
  },

  waiting(companyId: string) {
    return apiClient.get<WaitingOffer[]>(`${base(companyId)}/replacement-requests/waiting`);
  },

  /** A manager gives the shift to somebody who said yes, warnings included. */
  confirm(companyId: string, requestId: number, personId: number, version?: string) {
    return apiClient.post(`${base(companyId)}/replacement-requests/${requestId}/accept`, { personId, acceptWarnings: true, ...(version ? { version } : {}) });
  },
};
