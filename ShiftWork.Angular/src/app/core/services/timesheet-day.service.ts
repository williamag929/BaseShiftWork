import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from 'src/environments/environment';
import { SummaryShiftIssue } from './summary-shift.service';

/** Times are wall time at the site, HH:mm. Null = that punch was not recorded. */
export interface TimesheetShift {
  clockInId: string | null;
  clockOutId: string | null;
  locationId: number | null;
  start: string | null;
  end: string | null;
  /** Null = leave the break to the company's rule. */
  breakMinutes: number | null;
  breakAutoDeducted?: boolean;
  /** The break shown is the company's rule, and other times could give another. */
  breakByRule?: boolean;
  /** The person typed the break, so the server keeps it. */
  breakTyped?: boolean;
  workedMinutes?: number;
  issue?: SummaryShiftIssue | null;
  notes?: PunchNote[] | null;
  photos?: PunchPhoto[] | null;
}

export interface PunchPhoto { punch: 'clockin' | 'clockout'; photoUrl: string | null; takenAt?: string | null; }

/** What happened to a punch on its way in: the phone's clock was wrong, or it arrived long after. */
export interface PunchNote { punch: 'clockin' | 'clockout'; clockCorrectedMinutes: number | null; arrivedLateHours: number | null; }

export interface TimesheetCorrection { at: string; by: string; reason: string; before: string; after: string; }

/** What the person answered at one of the day's punches. The question is null when it was deleted. */
export interface TimesheetAnswer { at: string | null; question: string | null; answer: string; type?: string | null; }

export interface TimesheetDay {
  personId: number;
  personName: string;
  day: string;
  version: string;
  shifts: TimesheetShift[];
  corrections: TimesheetCorrection[];
  answers: TimesheetAnswer[];
  ownApproval?: 'another' | 'self' | null;
}

@Injectable({ providedIn: 'root' })
export class TimesheetDayService {
  constructor(private http: HttpClient) {}

  get(companyId: string, personId: number, day: string): Observable<TimesheetDay> {
    return this.http.get<TimesheetDay>(this.url(companyId, personId, day));
  }

  /** Sends every shift the day should have; one that is left out is removed. */
  correct(companyId: string, personId: number, day: string, version: string, reason: string, shifts: TimesheetShift[], confirmed = false): Observable<TimesheetDay> {
    const rows = shifts.map(({ clockInId, clockOutId, locationId, start, end, breakMinutes, breakTyped }) => ({ clockInId, clockOutId, locationId, start: start || null, end: end || null, breakMinutes, ...(breakTyped && { breakTyped }) }));
    return this.http.put<TimesheetDay>(this.url(companyId, personId, day), { version, reason, shifts: rows, confirmed });
  }

  private url(companyId: string, personId: number, day: string): string {
    return `${environment.apiUrl}/companies/${companyId}/timesheet-days/${personId}/${day}`;
  }
}
