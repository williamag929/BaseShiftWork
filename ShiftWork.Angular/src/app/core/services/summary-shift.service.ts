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
  corrected?: boolean;
  status?: 'not_shifted' | 'shifted' | 'approved' | 'avoid';
  approvedBy?: number | null;
  approvedAt?: string | null;
  approvedByThemselves?: boolean;
  /** Set on your own days: another person must approve them, or you may because nobody else can. */
  ownApproval?: 'another' | 'self' | null;
  /** Worked at a site the viewer does not see, too: only somebody who sees both approves or corrects the day. */
  needsBothSites?: boolean;
}

/** Days as yyyy-MM-dd, both included. */
export interface PayPeriod { start: string; end: string; }

/** Hours past a limit are overtime. 0 = no limit. */
export interface PayPeriods { current: PayPeriod; previous: PayPeriod; weeklyLimitHours: number; dailyLimitHours: number; }

export interface OvertimePerson {
  personId: number;
  name: string;
  workedHours: number;
  /** Still planned until the end of the week. */
  plannedHours: number;
  overtimeHours: number;
  expectedOvertimeHours: number;
}

/** This week, against the company's limits. 0 = no limit. */
export interface OvertimeOutlook { weekStart: string; weekEnd: string; weeklyLimitHours: number; dailyLimitHours: number; people: OvertimePerson[]; }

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

  getPayPeriods(companyId: string): Observable<PayPeriods> {
    return this.http.get<PayPeriods>(`${this.apiUrl}/companies/${companyId}/ScheduleShiftSummaries/pay-periods`);
  }

  getOvertimeOutlook(companyId: string): Observable<OvertimeOutlook> {
    return this.http.get<OvertimeOutlook>(`${this.apiUrl}/companies/${companyId}/ScheduleShiftSummaries/overtime-outlook`);
  }

  upsertApproval(
    companyId: string,
    payload: { personId: number; day: string; status: 'not_shifted' | 'shifted' | 'approved' | 'avoid'; notes?: string }
  ): Observable<any> {
    return this.http.put(`${this.apiUrl}/companies/${companyId}/ShiftSummaryApprovals`, payload);
  }
}
