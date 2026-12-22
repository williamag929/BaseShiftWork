import { Injectable } from '@angular/core';
import { HttpClient, HttpHeaders } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';

export interface SignUpRequest {
  email: string;
  displayName: string;
  companyName: string;
  companyEmail: string;
  companyPhone?: string;
  timeZone: string;
  language?: string;
}

export interface SandboxStatusResponse {
  hasSandboxData: boolean;
  sandboxPersonCount: number;
  sandboxAreaCount: number;
  sandboxLocationCount: number;
}

@Injectable({
  providedIn: 'root'
})
export class RegistrationService {
  private readonly apiUrl = environment.apiUrl;

  constructor(private http: HttpClient) {}

  private jsonHeaders() {
    return { headers: new HttpHeaders({ 'Content-Type': 'application/json' }) };
  }

  /** No password: it is chosen from the email, so nobody can sign up with someone else's address. */
  signUp(request: SignUpRequest): Observable<unknown> {
    return this.http.post(`${this.apiUrl}/auth/sign-up`, request, this.jsonHeaders());
  }

  resend(email: string): Observable<unknown> {
    return this.http.post(`${this.apiUrl}/auth/email/resend`, { email }, this.jsonHeaders());
  }

  getSandboxStatus(companyId: string): Observable<SandboxStatusResponse> {
    return this.http.get<SandboxStatusResponse>(
      `${this.apiUrl}/companies/${companyId}/sandbox/status`
    );
  }

  hideSandboxData(companyId: string, entityTypes: string[] = ['All']): Observable<void> {
    return this.http.post<void>(
      `${this.apiUrl}/companies/${companyId}/sandbox/hide`,
      { entityTypes },
      this.jsonHeaders()
    );
  }

  resetSandboxData(companyId: string): Observable<void> {
    return this.http.post<void>(
      `${this.apiUrl}/companies/${companyId}/sandbox/reset`,
      {},
      this.jsonHeaders()
    );
  }

  deleteSandboxData(companyId: string): Observable<void> {
    return this.http.post<void>(
      `${this.apiUrl}/companies/${companyId}/sandbox/delete`,
      {},
      this.jsonHeaders()
    );
  }
}
