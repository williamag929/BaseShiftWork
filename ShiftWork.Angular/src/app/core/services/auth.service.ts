import { HttpClient } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Store } from '@ngrx/store';
import { Observable, combineLatest, of } from 'rxjs';
import { catchError, distinctUntilChanged, map, shareReplay, switchMap } from 'rxjs/operators';
import { ToastrService } from 'ngx-toastr';
import { AppState } from 'src/app/store/app.state';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { environment } from '../../../environments/environment';
import { People } from '../models/people.model';
import { PeopleService } from './people.service';
import { SessionService } from './session.service';

/** What the screens need to know about the person signed in. The session itself is SessionService. */
@Injectable({ providedIn: 'root' })
export class AuthService {
  readonly activeCompany$: Observable<any> = this.store.select(selectActiveCompany);

  /** Their employee record in the chosen company, or null when they have none. */
  readonly user$: Observable<People | null> = combineLatest([this.session.me$, this.activeCompany$]).pipe(
    map(([me, company]) => me?.companies.find((c) => c.companyId === company?.companyId)),
    distinctUntilChanged((a, b) => a?.companyId === b?.companyId && a?.personId === b?.personId),
    switchMap((mine) => mine?.personId ? this.people.getPerson(mine.companyId, mine.personId).pipe(catchError(() => of(null))) : of(null)),
    shareReplay({ bufferSize: 1, refCount: true }),
  );

  constructor(private session: SessionService, private store: Store<AppState>, private people: PeopleService, private http: HttpClient, private toastr: ToastrService) {}

  async signOut(): Promise<void> {
    try {
      await this.session.signOut();
    } catch {
      this.toastr.error($localize`:@@auth.sign_out_failed:You are still signed in. Check your connection and try again.`);
    }
  }

  getToken(): Promise<string | null> { return this.session.token(); }

  /** Company-scoped PIN check (the API only looks at people of this company and rate-limits guesses). */
  verifyPin(companyId: string, personId: number, pin: string): Observable<{ verified: boolean }> {
    return this.http.post<{ verified: boolean }>(`${environment.apiUrl}/companies/${companyId}/people/${personId}/verify-pin`, { pin });
  }

  /** For invitations sent before own accounts. */
  acceptInvite(token: string, companyId: string, personId: number, email: string, password: string): Observable<unknown> {
    return this.http.post(`${environment.apiUrl}/auth/accept-invite`, { token, companyId, personId, email, password });
  }
}
