import { Component, OnInit } from '@angular/core';
import { Location } from '@angular/common';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { SessionService, WebSession, browserName } from 'src/app/core/services/session.service';
import { accountProblem, passwordProblem, problemCode } from 'src/app/core/utils/account-problem';
import { LzButtonDirective, LzLogoComponent } from 'src/app/shared/ui';
import { environment } from 'src/environments/environment';
import { SignInCodeComponent } from '../code/code.component';
import { enter } from '../sign-in/sign-in.component';

export type AccountLinkKind = 'verify' | 'reset' | 'create' | 'invitation';
interface Invitation { companyName: string; personName: string; email: string; hasAccount: boolean; }

/** The page an account email opens, on any device. With a password it also signs in, so nobody types it twice. */
@Component({
  selector: 'app-account-link',
  standalone: true,
  imports: [FormsModule, RouterLink, LzButtonDirective, LzLogoComponent, SignInCodeComponent],
  templateUrl: './account-link.component.html',
  styleUrls: ['../account-card.css'],
})
export class AccountLinkComponent implements OnInit {
  kind: AccountLinkKind = 'verify';
  state: 'loading' | 'form' | 'code' | 'done' | 'bad-link' | 'failed' = 'loading';
  invitation?: Invitation;
  password = '';
  confirmation = '';
  show = false;
  sending = false;
  problem = '';
  ticket = '';
  signedIn = false;
  readonly onPhone = /android|iphone|ipad/i.test(navigator.userAgent);
  private token = '';

  constructor(private route: ActivatedRoute, private http: HttpClient, private location: Location,
    private session: SessionService, private router: Router) {}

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
    if (this.choosing) this.problem = passwordProblem(this.password, this.confirmation);
    if (this.problem) return;
    await this.send();
  }

  retry(): Promise<void> { this.state = 'loading'; this.problem = ''; return this.ngOnInit(); }

  private async send(): Promise<void> {
    this.sending = true;
    const password = this.password || undefined;
    const [path, body] = this.kind === 'verify' ? ['email/verify', { token: this.token, password, client: 'web', device: browserName() }]
      : this.kind === 'invitation' ? ['invitations/accept', { token: this.token, password, client: 'web', device: browserName() }]
      : ['password/reset', { token: this.token, password }];
    try {
      const answer = await firstValueFrom(this.http.post<WebSession | { ticket: string } | null>(this.api(path as string), body));
      this.password = this.confirmation = '';
      if (answer && 'ticket' in answer) { this.ticket = answer.ticket; this.state = 'code'; return; }
      // The link worked even if the account can't be read now: "Continue" then asks to sign in.
      if (answer && 'accessToken' in answer) await this.session.start(answer).then(() => (this.signedIn = true), () => {});
      this.state = 'done';
    } catch (error) {
      this.fail(error);
    } finally {
      this.sending = false;
    }
  }

  codeDone(): void { this.signedIn = true; this.state = 'done'; }
  /** The link did its work. What is left is signing in as always. */
  codeExpired(): void { this.state = 'done'; }

  /** Confirming the email of a new company ends in the first steps of that company. */
  continue(): void { void enter(this.router, this.kind === 'verify' ? '/onboarding' : null); }

  private fail(error: unknown): void {
    const code = problemCode(error);
    if (code === 'password_required') { this.state = 'form'; return; }
    // Somebody opening the link again, when the first reply never arrived.
    if (code === 'already_confirmed') { this.state = 'done'; return; }
    if ((error as HttpErrorResponse).status === 404) { this.state = 'bad-link'; return; }
    this.problem = accountProblem(code);
    // Nothing to fill in yet: the link itself could not be checked.
    this.state = (this.kind === 'verify' && !this.password) || (this.kind === 'invitation' && !this.invitation) ? 'failed' : 'form';
  }

  private api(path: string): string { return `${environment.apiUrl}/auth/${path}`; }
}
