import { Injectable } from '@angular/core';
import { Location } from '../models/location.model';
import { HttpClient, HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { Observable, throwError } from 'rxjs';
import { catchError, map } from 'rxjs/operators';
import { environment } from '../../../environments/environment';

/** The API calls it timeZone. Without this the site form loses the saved zone and overwrites it. */
function readZone(location: Location & { timeZone?: string }): Location {
  const { timeZone, ...rest } = location;
  return { ...rest, timezone: timeZone ?? location.timezone };
}

/** The server refused the site; the code says which rule. */
export class LocationRefusedError extends Error {
  constructor(readonly code: string) {
    super(code);
  }
}

@Injectable({
  providedIn: 'root'
})
export class LocationService {

  private readonly apiUrl = environment.apiUrl;

  constructor(private http: HttpClient) { }

  private getHttpOptions() {
    return {
      headers: new HttpHeaders({
        'Content-Type': 'application/json'
      })
    };
  }

  getLocations(companyId: string): Observable<Location[]> {
    return this.http.get<Location[]>(`${this.apiUrl}/companies/${companyId}/locations`)
      .pipe(
        map(list => list.map(readZone)),
        catchError(this.handleError)
      );
  }

  getLocation(companyId: string, id: number): Observable<Location> {
    return this.http.get<Location>(`${this.apiUrl}/companies/${companyId}/locations/${id}`)
      .pipe(
        map(readZone),
        catchError(this.handleError)
      );
  }

  createLocation(companyId: string, location: Location): Observable<Location> {
    return this.http.post<Location>(`${this.apiUrl}/companies/${companyId}/locations`, location, this.getHttpOptions())
      .pipe(
        map(readZone),
        catchError(this.handleError)
      );
  }

  updateLocation(companyId: string, id: number, location: Location): Observable<Location> {
    return this.http.put<Location>(`${this.apiUrl}/companies/${companyId}/locations/${id}`, location, this.getHttpOptions())
      .pipe(
        map(readZone),
        catchError(this.handleError)
      );
  }

  /** The site's tag link, created only if it has none. */
  ensureNfcTag(companyId: string, id: number): Observable<Location> {
    return this.http.post<Location>(`${this.apiUrl}/companies/${companyId}/locations/${id}/nfc-tag`, {}, this.getHttpOptions())
      .pipe(
        map(readZone),
        catchError(this.handleError)
      );
  }

  /** New tag key for the site; the old tag link stops working immediately. */
  regenerateNfcTag(companyId: string, id: number): Observable<Location> {
    return this.http.post<Location>(`${this.apiUrl}/companies/${companyId}/locations/${id}/nfc-tag/regenerate`, {}, this.getHttpOptions())
      .pipe(
        map(readZone),
        catchError(this.handleError)
      );
  }

  deleteLocation(companyId: string, id: number): Observable<void> {
    return this.http.delete<void>(`${this.apiUrl}/companies/${companyId}/locations/${id}`, this.getHttpOptions())
      .pipe(
        catchError(this.handleError)
      );
  }

  private handleError(error: HttpErrorResponse) {
    const code = error.error?.code;
    if (typeof code === 'string' && code.startsWith('location_')) return throwError(() => new LocationRefusedError(code));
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