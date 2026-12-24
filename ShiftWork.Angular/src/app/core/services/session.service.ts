import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import { HttpBackend, HttpClient, HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { Injectable, OnDestroy, inject } from '@angular/core';
import { Router } from '@angular/router';
import { Store } from '@ngrx/store';
import { BehaviorSubject, firstValueFrom } from 'rxjs';
import { take } from 'rxjs/operators';
import { AppState } from 'src/app/store/app.state';
import { forgetCompanies } from 'src/app/store/company/company.actions';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { environment } from 'src/environments/environment';
import { ownPath } from '../utils/own-path';
import { PageService } from './page.service';
import { PermissionService } from './permission.service';

export interface MyCompany { companyId: string; name: string; roles: string[]; personId?: number | null; }
export interface Me {
  accountId: string; email: string; emailVerified: boolean; displayName: string; language?: string | null;
  secondStepOn: boolean; secondStepRequired: boolean; companies: MyCompany[];
}
/** What the server answers to a browser. The token that renews it travels in a cookie that no script can read. */
export interface WebSession { accessToken: string; accessExpiresAt: string; sessionExpiresAt: string; }

const RENEW_BEFORE = 60_000;
/** Where the sign-in of before own accounts kept things. */
const OLD_KEYS = ['user', 'authToken', 'CompanyId'];

const statusOf = (error: unknown): number => (error as HttpErrorResponse)?.status ?? 0;

/** The person signed in on this browser. The access token lives only in memory. */
@Injectable({ providedIn: 'root' })
export class SessionService implements OnDestroy {
  private readonly subject = new BehaviorSubject<Me | null>(null);
  readonly me$ = this.subject.asObservable();

  /** Without the interceptor, which asks this service for the token. */
  private readonly http: HttpClient;
  private readonly channel = typeof BroadcastChannel === 'undefined' ? null : new BroadcastChannel('loqzen-session');
  private access: { token: string; endsAt: number } | null = null;
  private restoring?: Promise<'in' | 'out' | 'offline'>;
  private renewing?: Promise<'renewed' | 'ended' | 'offline'>;

  private readonly confirms = inject(ConfirmService);

  constructor(backend: HttpBackend, private store: Store<AppState>, private permissions: PermissionService, private router: Router, private page: PageService) {
    this.http = new HttpClient(backend);
    for (const key of OLD_KEYS) {
      try { localStorage.removeItem(key); sessionStorage.removeItem(key); } catch { /* storage unavailable: nothing was kept */ }
    }
    if (this.channel) this.channel.onmessage = ({ data }) => this.heard(data);
  }

  ngOnDestroy(): void { this.channel?.close(); }

  get me(): Me | null { return this.subject.value; }

  async signIn(email: string, password: string, remember: boolean): Promise<{ ticket: string } | Me> {
    const answer = await this.post<WebSession | { ticket: string }>('sign-in', { email, password, client: 'web', device: browserName(), remember });
    return 'ticket' in answer.body! ? { ticket: answer.body.ticket } : this.start(answer.body as WebSession, answer.headers);
  }

  async signInCode(ticket: string, code: string): Promise<Me> {
    const answer = await this.post<WebSession>('sign-in/code', { ticket, code });
    return this.start(answer.body!, answer.headers);
  }

  /** Also after an invitation or a confirmed email, which answer with a session too. */
  async start(answer: WebSession, headers?: HttpHeaders): Promise<Me> {
    this.keep(answer, headers);
    const me = await this.reload();
    this.restoring = Promise.resolve('in');
    this.channel?.postMessage({ type: 'in', accountId: me.accountId });
    return me;
  }

  /** Reads the account again, for instance after turning on the second step. */
  async reload(): Promise<Me> {
    const me = await firstValueFrom(this.http.get<Me>(this.api('me'), { headers: { Authorization: `Bearer ${this.access?.token}` } }));
    const chosen = await firstValueFrom(this.store.select(selectActiveCompany).pipe(take(1)));
    if (chosen && !me.companies.some((c) => c.companyId === chosen.companyId)) this.store.dispatch(forgetCompanies());
    this.subject.next(me);
    return me;
  }

  /** Once per page load; every caller shares it. Without connection it may be asked again. */
  restore(): Promise<'in' | 'out' | 'offline'> {
    return this.restoring ??= this.tryRestore().then((result) => {
      if (result !== 'in') this.restoring = undefined;
      return result;
    });
  }

  private async tryRestore(): Promise<'in' | 'out' | 'offline'> {
    const renewed = await this.renew();
    if (renewed !== 'renewed') return renewed === 'ended' ? 'out' : 'offline';
    try {
      await this.reload();
      return 'in';
    } catch (error) {
      this.access = null;
      return statusOf(error) === 401 ? 'out' : 'offline';
    }
  }

  async token(): Promise<string | null> {
    if (!this.me && await this.restore() !== 'in') return null;
    if (this.access && this.access.endsAt - Date.now() < RENEW_BEFORE) await this.renew();
    return this.access?.token ?? null;
  }

  /** One request at a time, in this page and among the pages of this browser: they share the cookie. */
  renew(): Promise<'renewed' | 'ended' | 'offline'> {
    return this.renewing ??= this.alone(() => this.tryRenew()).finally(() => (this.renewing = undefined));
  }

  private async alone<T>(work: () => Promise<T>): Promise<T> {
    return navigator.locks ? await navigator.locks.request('loqzen-renew', work) as T : work();
  }

  private async tryRenew(): Promise<'renewed' | 'ended' | 'offline'> {
    try {
      const answer = await this.post<WebSession>('renew', {});
      if (this.me && accountOf(answer.body!.accessToken) !== this.me.accountId) {
        this.leave(); // Somebody else signed in on this browser.
        return 'ended';
      }
      this.keep(answer.body!, answer.headers);
      return 'renewed';
    } catch (error) {
      // 403: this page is open at an address that isn't the one of the web, so it can never renew.
      if (![401, 403].includes(statusOf(error))) return 'offline';
      if (this.me) this.leave();
      return 'ended';
    }
  }

  /** Fails without connection, and then the person is still signed in: only the server can clear the cookie. */
  async signOut(): Promise<void> {
    try {
      await this.post('sign-out', {}, { Authorization: `Bearer ${await this.token()}` });
    } catch (error) {
      if (statusOf(error) !== 401 || await this.renew() !== 'ended') throw error;
      return;
    }
    this.channel?.postMessage({ type: 'out' });
    this.leave(false);
  }

  /** The server has already ended every session and cleared the cookie. */
  deleted(): void {
    this.channel?.postMessage({ type: 'out' });
    this.forget();
    this.page.open('/delete-account?done=1');
  }

  /** The Admin role needs a second step, in the companies where the person has it. */
  needsSecondStep(companyId: string | undefined): boolean {
    const me = this.me;
    return !!me && me.secondStepRequired && !me.secondStepOn && !!me.companies.find((c) => c.companyId === companyId)?.roles.includes('Admin');
  }

  askSecondStep(): void {
    const url = this.router.url;
    if (!url.startsWith('/account')) void this.router.navigate(['/account/second-step'], { queryParams: { next: ownPath(url) } });
  }

  private heard(message: { type: 'in' | 'out'; accountId?: string }): void {
    if (this.me && (message.type === 'out' || message.accountId !== this.me.accountId)) this.leave();
  }

  private forget(): void {
    this.access = null;
    this.restoring = undefined;
    this.subject.next(null);
    this.permissions.clearClaims();
    this.store.dispatch(forgetCompanies());
    this.confirms.dismiss();
  }

  private leave(comeBack = true): void {
    this.forget();
    const next = comeBack ? ownPath(this.router.url) : null;
    this.page.open('/auth/sign-in' + (next ? `?next=${encodeURIComponent(next)}` : ''));
  }

  private keep(answer: WebSession, headers?: HttpHeaders): void {
    // Measured with the server's clock, so a computer with the wrong time doesn't renew on every request.
    const sent = Date.parse(headers?.get('Date') ?? '') || Date.now();
    this.access = { token: answer.accessToken, endsAt: Date.now() + Date.parse(answer.accessExpiresAt) - sent };
  }

  private post<T>(path: string, body: unknown, headers?: Record<string, string>) {
    return firstValueFrom(this.http.post<T>(this.api(path), body, { headers, observe: 'response' }));
  }

  private api(path: string): string { return `${environment.apiUrl}/auth/${path}`; }
}

function accountOf(token: string): string | null {
  try { return JSON.parse(atob(token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/'))).sub; } catch { return null; }
}

/** To recognize it in the list of devices. */
export function browserName(agent = navigator.userAgent): string {
  const browser = /Edg\//.test(agent) ? 'Edge' : /OPR\//.test(agent) ? 'Opera' : /Firefox|FxiOS/.test(agent) ? 'Firefox' : /Chrome|CriOS/.test(agent) ? 'Chrome' : /Safari/.test(agent) ? 'Safari' : 'Web';
  const system = /Windows/.test(agent) ? 'Windows' : /iPhone|iPad/.test(agent) ? 'iOS' : /Android/.test(agent) ? 'Android' : /Mac OS/.test(agent) ? 'Mac' : /Linux/.test(agent) ? 'Linux' : '';
  return system ? `${browser} · ${system}` : browser;
}
