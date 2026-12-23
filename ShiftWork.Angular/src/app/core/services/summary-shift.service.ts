import { Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from 'src/environments/environment';

export type SummaryShiftIssue = 'open' | 'missing-clock-out' | 'missing-clock-in' | 'auto-clock-out';

export interface SummaryShift {
  day: string;
  personId: number;
  personName: string;
  locationId: number;
  locationName: string;
  areaId: number;
  areaName: string;
  minStartTime: string | null;
  maxEndTime: string | null;
  breakTime: number;
  totalHours: number;
  regularHours: number;
  overtimeHours: number;
  breakAutoDeducted?: boolean;
  shiftCount?: number;
  issue?: SummaryShiftIssue | null;
  changedAfterApproval?: boolean;
  approvedWithoutHours?: boolean;
  status?: 'not_shifted' | 'shifted' | 'approved' | 'avoid';
  approvedBy?: number | null;
  approvedAt?: string | null;
}

/** Days as yyyy-MM-dd, both included. */
export interface PayPeriod { start: string; end: string; }

@Injectable({
  providedIn: 'root'
})
export class SummaryShiftService {

  private readonly apiUrl = environment.apiUrl;

  constructor(private http: HttpClient) { }

  getSummaryShifts(
    companyId: string,
    startDate: string,
    endDate: string,
    locationId?: number,
    personId?: number
  ): Observable<SummaryShift[]> {
    let params = new HttpParams()
      .set('startDate', startDate)
      .set('endDate', endDate);

    if (locationId) {
      params = params.set('locationId', locationId.toString());
    }

    if (personId) {
      params = params.set('personId', personId.toString());
    }

    return this.http.get<SummaryShift[]>(`${this.apiUrl}/companies/${companyId}/ScheduleShiftSummaries`, { params });
  }

  getPayPeriods(companyId: string): Observable<{ current: PayPeriod; previous: PayPeriod }> {
    return this.http.get<{ current: PayPeriod; previous: PayPeriod }>(`${this.apiUrl}/companies/${companyId}/ScheduleShiftSummaries/pay-periods`);
  }

  upsertApproval(
    companyId: string,
    payload: { personId: number; day: string; status: 'not_shifted' | 'shifted' | 'approved' | 'avoid'; notes?: string }
  ): Observable<any> {
    return this.http.put(`${this.apiUrl}/companies/${companyId}/ShiftSummaryApprovals`, payload);
  }
}
