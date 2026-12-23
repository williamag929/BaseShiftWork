import { HttpClient } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';

export interface KioskDevice {
  kioskDeviceId: number;
  name: string;
  status: 'pending' | 'expired' | 'active' | 'off';
  createdAt: string;
  activatedAt?: string | null;
  lastSeenAt?: string | null;
  locationName?: string | null;
}

export interface KioskDeviceCode {
  kioskDeviceId: number;
  code: string;
  expiresAt: string;
}

export interface RefusedPunch {
  kioskRefusedPunchId: number;
  personId: number;
  personName: string;
  eventType: string;
  eventDate: string;
  /** The tap in the site's wall time, without zone. */
  localTime?: string | null;
  locationName?: string | null;
  reason: string;
  source?: 'phone' | 'tablet';
  /** Whole hours between the tap and its arrival. */
  arrivedLateHours?: number;
}

@Injectable({ providedIn: 'root' })
export class KioskDeviceService {
  constructor(private http: HttpClient) {}

  private url(companyId: string): string {
    return `${environment.apiUrl}/companies/${companyId}/kiosk-devices`;
  }

  list(companyId: string): Observable<KioskDevice[]> {
    return this.http.get<KioskDevice[]>(this.url(companyId));
  }

  create(companyId: string, name: string): Observable<KioskDeviceCode> {
    return this.http.post<KioskDeviceCode>(this.url(companyId), { name });
  }

  switchOff(companyId: string, kioskDeviceId: number): Observable<void> {
    return this.http.post<void>(`${this.url(companyId)}/${kioskDeviceId}/switch-off`, {});
  }

  getRequireKey(companyId: string): Observable<{ required: boolean }> {
    return this.http.get<{ required: boolean }>(`${this.url(companyId)}/require-key`);
  }

  refusedPunches(companyId: string, page: number): Observable<{ items: RefusedPunch[]; total: number }> {
    return this.http.get<{ items: RefusedPunch[]; total: number }>(
      `${environment.apiUrl}/companies/${companyId}/kiosk-refused-punches`, { params: { page } });
  }

  markReviewed(companyId: string, refusedPunchId: number): Observable<void> {
    return this.http.post<void>(`${environment.apiUrl}/companies/${companyId}/kiosk-refused-punches/${refusedPunchId}/reviewed`, {});
  }

  acceptRefused(companyId: string, refusedPunchId: number, reason: string, confirmed = false): Observable<void> {
    return this.http.post<void>(
      `${environment.apiUrl}/companies/${companyId}/kiosk-refused-punches/${refusedPunchId}/accept`, confirmed ? { reason, confirmed } : { reason });
  }

  setRequireKey(companyId: string, required: boolean): Observable<void> {
    return this.http.put<void>(`${this.url(companyId)}/require-key`, { required });
  }
}
