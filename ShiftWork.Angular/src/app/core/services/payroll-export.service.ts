import { Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from 'src/environments/environment';

export type PayrollShape = 'day' | 'totals';

/** Days as yyyy-MM-dd, both included. */
export interface PayrollQuery { from: string; to: string; shape: PayrollShape; locationId: number | null; }

export type PayrollReason = 'waiting' | 'changed' | 'open' | 'missing-clock-out' | 'missing-clock-in' | 'break-took-all' | 'no-hours';

export interface PayrollLeftOut { personId: number; personName: string; day: string; reason: PayrollReason; }

export interface PayrollTimeOff { personId: number; personName: string; from: string; to: string; type: string; reason: 'unpaid' | 'not-paid-setting' | 'hours-unknown' | 'sick-no-request' | 'off-no-request'; }

/** What the file will hold and what was left out of it. */
export interface PayrollPreview {
  fileName: string;
  rows: unknown[];
  people: number;
  regularHours: number;
  overtimeHours: number;
  timeOffHours: number;
  leftOut: PayrollLeftOut[];
  avoidedDays: number;
  avoidedHours: number;
  timeOffNotIncluded: PayrollTimeOff[];
  withoutEmployeeNumber: { personId: number; personName: string }[];
  hoursWithoutCostCode: number;
  partial: boolean;
  timeOffHidden: boolean;
  overtimeMayChange: boolean;
  approvedWithoutHours: number;
  workedOnTimeOff: number;
  samplePeopleLeftOut: number;
  periodNotOver: boolean;
  paidTimeOffTypes: string[];
  autoBreakShifts: number;
  autoBreakHours: number;
  /** A download says which preview it is of; the server refuses one that no longer matches. */
  fingerprint: string;
}

@Injectable({ providedIn: 'root' })
export class PayrollExportService {
  constructor(private http: HttpClient) {}

  preview(companyId: string, query: PayrollQuery): Observable<PayrollPreview> {
    return this.http.get<PayrollPreview>(this.url(companyId), { params: this.params(query) });
  }

  file(companyId: string, query: PayrollQuery, fingerprint: string): Observable<Blob> {
    return this.http.get(`${this.url(companyId)}/file`, { params: this.params(query).set('fingerprint', fingerprint), responseType: 'blob' });
  }

  private url(companyId: string): string {
    return `${environment.apiUrl}/companies/${companyId}/payroll-export`;
  }

  private params({ from, to, shape, locationId }: PayrollQuery): HttpParams {
    const params = new HttpParams().set('from', from).set('to', to).set('shape', shape);
    return locationId ? params.set('locationId', locationId) : params;
  }
}
