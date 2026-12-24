import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from 'src/environments/environment';
import { CreateReplacementRequest, NotifyReplacementDto, NotifyReplacementResult, ReplacementRequest, ShiftOffers, WaitingOffer } from '../models/replacement-request.model';

@Injectable({ providedIn: 'root' })
export class ReplacementRequestService {
  private apiUrl = environment.apiUrl;

  constructor(private http: HttpClient) {}

  createReplacementRequest(companyId: string, payload: CreateReplacementRequest): Observable<ReplacementRequest> {
    return this.http.post<ReplacementRequest>(`${this.apiUrl}/companies/${companyId}/replacement-requests`, payload);
  }

  notifyReplacementCandidates(companyId: string, requestId: number, payload: NotifyReplacementDto): Observable<NotifyReplacementResult> {
    return this.http.post<NotifyReplacementResult>(`${this.apiUrl}/companies/${companyId}/replacement-requests/${requestId}/notify`, payload);
  }

  getShiftOffers(companyId: string, shiftId: number): Observable<ShiftOffers> {
    return this.http.get<ShiftOffers>(`${this.apiUrl}/companies/${companyId}/replacement-requests/shift/${shiftId}/offers`);
  }

  getWaitingOffers(companyId: string): Observable<WaitingOffer[]> {
    return this.http.get<WaitingOffer[]>(`${this.apiUrl}/companies/${companyId}/replacement-requests/waiting`);
  }

  accept(companyId: string, requestId: number, personId: number, acceptWarnings: boolean, version?: string): Observable<ReplacementRequest> {
    return this.http.post<ReplacementRequest>(`${this.apiUrl}/companies/${companyId}/replacement-requests/${requestId}/accept`, { personId, acceptWarnings, ...(version ? { version } : {}) });
  }
}
