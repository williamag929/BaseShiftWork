import { Component, OnInit } from '@angular/core';
import { Location } from '@angular/common';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, UrlSegment, Route } from '@angular/router';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { LzButtonDirective } from 'src/app/shared/ui';
import { environment } from 'src/environments/environment';

export type AccountLinkKind = 'verify' | 'reset' | 'create' | 'invitation';
interface Invitation { companyName: string; personName: string; email: string; hasAccount: boolean; }

/** "verify-email" without a token is the older Firebase page. */
export const hasToken = (_: Route, __: UrlSegment[]): boolean =>
  !!inject(Router).getCurrentNavigation()?.extractedUrl.queryParamMap.get('token');

/** The page an account email opens, on any device. It signs nobody in on the web yet: that comes with the web's own sign-in. */
@Component({
  selector: 'app-account-link',
  standalone: true,
  imports: [FormsModule, LzButtonDirective],
  templateUrl: './account-link.component.html',
  styleUrls: ['./account-link.component.css'],
})
export class AccountLinkComponent implements OnInit {
  kind: AccountLinkKind = 'verify';
  state: 'loading' | 'form' | 'done' | 'bad-link' | 'failed' = 'loading';
  invitation?: Invitation;
  password = '';
  confirmation = '';
  show = false;
  sending = false;
  problem = '';
  readonly onPhone = /android|iphone|ipad/i.test(navigator.userAgent);
  private token = '';

  constructor(private route: ActivatedRoute, private http: HttpClient, private location: Location) {}

  /** Someone with an account proves it with the password they have. Everybody else chooses one, twice. */
  get choosing(): boolean { return !this.invitation?.hasAccount; }

  async ngOnInit(): Promise<void> {
    this.kind = this.route.snapshot.data['kind'];
    this.token = this.route.snapshot.queryParamMap.get('token') ?? '';
    // Out of the address bar, so it doesn't stay in the history or get copied with the address.
    this.location.replaceState(this.location.path().split('?')[0]);
    if (!this.token) { this.state = 'bad-link'; return; }

    if (this.kind === 'verify') { await this.send(); return; }
    if (this.kind === 'invitation') {
      try {
        this.invitation = await firstValueFrom(this.http.get<Invitation>(this.api(`invitations/${encodeURIComponent(this.token)}`)));
      } catch (error) { this.fail(error); return; }
    }
    this.state = 'form';
  }

  async submit(): Promise<void> {
    if (this.sending) return;
    this.problem = '';
    if (this.choosing && this.password.length < 10) { this.problem = this.message('too_short'); return; }
    if (this.choosing && this.password !== this.confirmation) {
      this.problem = $localize`:@@auth.account_link.mismatch:The two passwords are different.`;
      return;
    }
    await this.send();
  }

  retry(): Promise<void> { this.state = 'loading'; this.problem = ''; return this.ngOnInit(); }

  private async send(): Promise<void> {
    this.sending = true;
    const password = this.password || undefined;
    const [path, body] = this.kind === 'verify' ? ['email/verify', { token: this.token, password }]
      : this.kind === 'invitation' ? ['invitations/accept', { token: this.token, password, client: 'web', device: 'Web' }]
      : ['password/reset', { token: this.token, password }];
    try {
      await firstValueFrom(this.http.post(this.api(path as string), body));
      this.password = this.confirmation = '';
      this.state = 'done';
    } catch (error) {
      this.fail(error);
    } finally {
      this.sending = false;
    }
  }

  private fail(error: unknown): void {
    const { status, error: body } = error as HttpErrorResponse;
    const code: string = body?.code ?? '';
    if (code === 'password_required') { this.state = 'form'; return; }
    if (status === 404) { this.state = 'bad-link'; return; }
    this.problem = this.message(code || (status === 401 ? 'wrong_password' : status === 429 ? 'locked' : 'offline'));
    // Nothing to fill in yet: the link itself could not be checked.
    this.state = (this.kind === 'verify' && !this.password) || (this.kind === 'invitation' && !this.invitation) ? 'failed' : 'form';
  }

  private message(code: string): string {
    switch (code) {
      case 'too_short': return $localize`:@@auth.account_link.too_short:Use 10 characters or more.`;
      case 'too_common': return $localize`:@@auth.account_link.too_common:Many people use that password. Choose another one.`;
      case 'same_as_email': return $localize`:@@auth.account_link.same_as_email:Your password can't be your email.`;
      case 'company_email_taken': return $localize`:@@auth.account_link.company_email_taken:Another company already uses that company email. Sign up again with a different one.`;
      case 'already_in_company': return $localize`:@@auth.account_link.already_in_company:You already belong to this company with another employee record. Ask your manager to check it.`;
      case 'wrong_sign_in':
      case 'wrong_password': return $localize`:@@auth.account_link.wrong_password:That isn't your Loqzen password.`;
      case 'locked': return $localize`:@@auth.account_link.locked:Too many tries. Wait a few minutes and try again.`;
      default: return $localize`:@@auth.account_link.offline:We couldn't reach Loqzen. Check your connection and try again.`;
    }
  }

  private api(path: string): string { return `${environment.apiUrl}/auth/${path}`; }
}
