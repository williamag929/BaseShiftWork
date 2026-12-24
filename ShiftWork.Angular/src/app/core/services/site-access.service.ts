import { HttpClient } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';

export interface SiteAccess {
  uid: string;
  name: string;
  email: string;
  roles: string[];
  limited: boolean;
  siteIds: number[];
  /** Where the person has shifts and punches: a proposal, nothing is saved. */
  suggestedSiteIds: number[];
}

/** The permission a role needs to work with every site. */
export const ALL_SITES = 'locations.all';

@Injectable({ providedIn: 'root' })
export class SiteAccessService {
  constructor(private http: HttpClient) {}

  list(companyId: string): Observable<SiteAccess[]> {
    return this.http.get<SiteAccess[]>(`${environment.apiUrl}/companies/${companyId}/site-access`);
  }

  save(companyId: string, uid: string, siteIds: number[]): Observable<unknown> {
    return this.http.put(`${environment.apiUrl}/companies/${companyId}/site-access/${encodeURIComponent(uid)}`, { siteIds });
  }
}
