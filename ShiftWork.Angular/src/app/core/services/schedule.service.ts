import { namesProblem } from 'src/app/shared/server-problem';
import { Injectable } from '@angular/core';
import { Schedule } from '../models/schedule.model';
import { HttpClient, HttpErrorResponse, HttpHeaders, HttpParams } from '@angular/common/http';
import { Observable, throwError } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { environment } from '../../../environments/environment';
import { ScheduleDetail } from '../models/schedule-detail.model';
import { PagedResult } from '../models/paged-result.model';

@Injectable({
  providedIn: 'root'
})
export class ScheduleService {

  private readonly apiUrl = environment.apiUrl;

  constructor(private http: HttpClient) { }

  private getHttpOptions() {
    return {
      headers: new HttpHeaders({
        'Content-Type': 'application/json'
      })
    };
  }

  getSchedules(companyId: string): Observable<Schedule[]> {
    return this.http.get<Schedule[]>(`${this.apiUrl}/companies/${companyId}/schedules`)
      .pipe(
        catchError(this.handleError)
      );
  }

  getSchedulesPaged(
    companyId: string,
    startDate?: string,
    endDate?: string,
    page: number = 1,
    pageSize: number = 200,
    personId?: number,
    locationId?: number,
    searchQuery?: string,
    includeVoided: boolean = false
  ): Observable<PagedResult<Schedule>> {
    let params = new HttpParams();
    if (startDate) {
      params = params.set('startDate', startDate);
    }
    if (endDate) {
      params = params.set('endDate', endDate);
    }
    if (personId) {
      params = params.set('personId', personId.toString());
    }
    if (locationId) {
      params = params.set('locationId', locationId.toString());
    }
    if (searchQuery) {
      params = params.set('searchQuery', searchQuery);
    }
    if (includeVoided) {
      params = params.set('includeVoided', 'true');
    }
    params = params.set('page', page.toString());
    params = params.set('pageSize', pageSize.toString());

    return this.http.get<PagedResult<Schedule>>(`${this.apiUrl}/companies/${companyId}/schedules/paged`, { params })
      .pipe(
        catchError(this.handleError)
      );
  }

  getSchedule(companyId: string, id: number): Observable<Schedule> {
    return this.http.get<Schedule>(`${this.apiUrl}/companies/${companyId}/schedules/${id}`)
      .pipe(
        catchError(this.handleError)
      );
  }

  createSchedule(companyId: string, schedule: Schedule): Observable<Schedule> {
    return this.http.post<Schedule>(`${this.apiUrl}/companies/${companyId}/schedules`, schedule, this.getHttpOptions())
      .pipe(
        catchError(this.handleError)
      );
  }

  updateSchedule(companyId: string, id: number, schedule: Schedule): Observable<Schedule> {
    return this.http.put<Schedule>(`${this.apiUrl}/companies/${companyId}/schedules/${id}`, schedule, this.getHttpOptions())
      .pipe(
        catchError(this.handleError)
      );
  }

  deleteSchedule(companyId: string, id: number): Observable<void> {
    return this.http.delete<void>(`${this.apiUrl}/companies/${companyId}/schedules/${id}`, this.getHttpOptions())
      .pipe(
        catchError(this.handleError)
      );
  }

  search(companyId: string, starDate: string, endDate: string, searchQuery = '', personId?: number, locationId?: number): Observable<ScheduleDetail[]> {
    let params = new HttpParams();
    if (starDate){ 
      params = params.set('startDate', starDate);
    }
    if (endDate){ 
      params = params.set('endDate', endDate);
    }
    if (personId) {
      params = params.set('personId', personId.toString());
    }
    if (locationId) {
      params = params.set('locationId', locationId.toString());
    }
    if (searchQuery) {
      params = params.set('searchQuery', searchQuery);
    }

    var result = this.http.get(`${this.apiUrl}/companies/${companyId}/schedules/search`, { params })
      .pipe(
        catchError(this.handleError)
      );



    return result as Observable<any>;
  }

  voidSchedule(companyId: string, scheduleId: number): Observable<Schedule> {
    return this.http.post<Schedule>(
      `${this.apiUrl}/companies/${companyId}/schedules/${scheduleId}/void`,
      {},
      this.getHttpOptions()
    ).pipe(
      catchError(this.handleError)
    );
  }

  private handleError(error: HttpErrorResponse) {
    let errorMessage = 'Unknown error!';
    if (error.error instanceof ErrorEvent) {
      // Client-side errors
      errorMessage = `Error: ${error.error.message}`;
    } else {
      // Server-side errors
      errorMessage = `Error Code: ${error.status}\nMessage: ${error.message}`;
    }
    console.error(errorMessage);
    // A refusal with a reason the screen can say keeps it.
    if (namesProblem(error) || error.error?.code || error.error?.errors?.length || error.error?.warnings?.length) return throwError(() => error);
    return throwError(() => new Error(errorMessage));
  }
}
