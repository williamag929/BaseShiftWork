import { Injectable } from '@angular/core';
import { People } from '../models/people.model';
import { HttpClient, HttpErrorResponse, HttpHeaders, HttpParams } from '@angular/common/http';
import { Observable, throwError, of } from 'rxjs';
import { catchError, map } from 'rxjs/operators';
import { environment } from '../../../environments/environment';
import { PlanLimitError } from '../errors/plan-limit.error';
import { LastAdminError } from '../errors/last-admin.error';

/** The server found somebody of this company with the same email or phone. */
export class DuplicatePersonError extends Error {
  static readonly fields: Record<string, 'email' | 'phone'> = { person_email_taken: 'email', person_phone_taken: 'phone' };

  constructor(readonly field: 'email' | 'phone', readonly inactive = false) {
    super(`person_${field}_taken`);
  }
}

export class InvalidEmailError extends Error {}

export class EmployeeNumberError extends Error {
  constructor(readonly reason: 'taken' | 'invalid', readonly inactive = false) {
    super(`person_employee_number_${reason}`);
  }
}

@Injectable({
  providedIn: 'root'
})
export class PeopleService {

  private readonly apiUrl = environment.apiUrl;

  constructor(private http: HttpClient) { }

  private getHttpOptions() {
    return {
      headers: new HttpHeaders({
        'Content-Type': 'application/json'
      })
    };
  }

  getPeople(companyId: string, pageNumber = 1, pageSize = 10, searchQuery = ''): Observable<People[]> {
    let params = new HttpParams()
      .set('pageNumber', pageNumber.toString())
      .set('pageSize', pageSize.toString());
    if (searchQuery) {
      params = params.set('searchQuery', searchQuery);
    }

    return this.http.get<People[]>(`${this.apiUrl}/companies/${companyId}/People`, { params })
      .pipe(
        catchError(this.handleError)
      );
  }

  getPerson(companyId: string, id: number): Observable<People> {
    return this.http.get<People>(`${this.apiUrl}/companies/${companyId}/People/${id}`)
      .pipe(
        catchError(this.handleError)
      );
  }

  createPerson(companyId: string, person: People, allowSharedPhone = false): Observable<People> {
    const query = allowSharedPhone ? '?allowSharedPhone=true' : '';
    return this.http.post<People>(`${this.apiUrl}/companies/${companyId}/People${query}`, person, this.getHttpOptions())
      .pipe(
        catchError(this.handleError)
      );
  }

  updatePerson(companyId: string, id: number, person: People): Observable<People> {
    return this.http.put<People>(`${this.apiUrl}/companies/${companyId}/People/${id}`, person, this.getHttpOptions())
      .pipe(
        catchError(this.handleError)
      );
  }

  deletePerson(companyId: string, id: number): Observable<void> {
    return this.http.delete<void>(`${this.apiUrl}/companies/${companyId}/People/${id}`, this.getHttpOptions())
      .pipe(
        catchError(this.handleError)
      );
  }

  getPersonStatus(companyId: string, personId: number): Observable<string> {
    return this.http.get<string | null>(`${this.apiUrl}/companies/${companyId}/people/${personId}/status`, { observe: 'body', responseType: 'text' as 'json' })
      .pipe(
        // Coalesce null/empty responses (e.g., 204 No Content) to empty string
        map((val: any) => (val ?? '') as string),
        // Treat 404 as "no status set" and return empty string instead of error
        catchError((err: HttpErrorResponse) => {
          if (err.status === 404 || err.status === 204) {
            return of('');
          }
          return this.handleError(err);
        })
      );
  }
  
  // Kiosk-specific (ShiftWork) status endpoints
  getPersonStatusShiftWork(companyId: string, personId: number): Observable<string> {
    return this.http.get<string | null>(`${this.apiUrl}/companies/${companyId}/people/${personId}/status-shiftwork`, { observe: 'body', responseType: 'text' as 'json' })
      .pipe(
        // Coalesce null/empty responses (e.g., 204 No Content) to empty string
        map((val: any) => (val ?? '') as string),
        // Treat 404 as "no kiosk status set" and return empty string instead of error
        catchError((err: HttpErrorResponse) => {
          if (err.status === 404 || err.status === 204) {
            return of('');
          }
          return this.handleError(err);
        })
      );
  }
  
  updatePersonStatus(companyId: string, personId: number, status: string): Observable<void> {
    return this.http.put<void>(`${this.apiUrl}/companies/${companyId}/people/${personId}/status`, { status }, this.getHttpOptions())
      .pipe(
        catchError(this.handleError)
      );
  }

  updatePersonStatusShiftWork(companyId: string, personId: number, status: string): Observable<void> {
    return this.http.put<void>(`${this.apiUrl}/companies/${companyId}/people/${personId}/status-shiftwork`, { status }, this.getHttpOptions())
      .pipe(
        catchError(this.handleError)
      );
  }

  getPersonByEmail(companyId: string, email: string): Observable<People> {
    return this.http.get<People>(`${this.apiUrl}/companies/${companyId}/people/by-email/${email}`)
      .pipe(
        catchError(this.handleError)
      );
  }

  private handleError(error: HttpErrorResponse) {
    const known = PlanLimitError.from(error) ?? LastAdminError.from(error);
    if (known) return throwError(() => known);
    const taken = error.status === 409 ? DuplicatePersonError.fields[error.error?.code] : undefined;
    if (taken) return throwError(() => new DuplicatePersonError(taken, !!error.error?.inactive));
    const code = error.error?.code;
    if (code === 'person_employee_number_taken') return throwError(() => new EmployeeNumberError('taken', !!error.error?.inactive));
    if (code === 'person_employee_number_invalid') return throwError(() => new EmployeeNumberError('invalid'));
    if (error.error?.code === 'person_email_invalid') return throwError(() => new InvalidEmailError());

    let errorMessage = 'Unknown error!';
    if (error.error instanceof ErrorEvent) {
      // Client-side errors
      errorMessage = `Error: ${error.error.message}`;
    } else {
      // Server-side errors
      errorMessage = `Error Code: ${error.status}\nMessage: ${error.message}`;
    }
    console.error(errorMessage);
    return throwError(() => new Error(errorMessage));
  }
}