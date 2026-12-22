import { HttpClient } from '@angular/common/http';
import { Component } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { accountProblem, problemCode } from 'src/app/core/utils/account-problem';
import { LzButtonDirective, LzLogoComponent } from 'src/app/shared/ui';
import { environment } from 'src/environments/environment';

@Component({
  selector: 'app-forgot-password',
  standalone: true,
  imports: [FormsModule, RouterLink, LzButtonDirective, LzLogoComponent],
  styleUrls: ['../account-card.css'],
  template: `
    <main class="page"><section class="card">
      <lz-logo class="logo" [size]="48"></lz-logo>
      @if (sent) {
        <h1 i18n="@@registration.verify_title">Check your email</h1>
        <p role="status" i18n="@@auth.forgot.sent">If {{ email }} has an account, we sent a link. It works for 30 minutes.</p>
      } @else {
        <h1 i18n="@@auth.forgot.title">Forgot your password?</h1>
        <p i18n="@@auth.forgot.text">We will email you a link to choose a new one.</p>
        <form (ngSubmit)="submit()">
          <label for="email" i18n="@@auth.login.email_label">Email address</label>
          <input id="email" name="email" type="email" [(ngModel)]="email" autocomplete="username" autocapitalize="off" spellcheck="false" required aria-describedby="problem" />
          <p id="problem" class="problem" role="alert">{{ problem }}</p>
          <button lzButton variant="primary" type="submit" [disabled]="sending || !email.trim()" i18n="@@auth.forgot.submit">Send link</button>
        </form>
      }
      <p class="links"><a routerLink="/auth/sign-in" i18n="@@auth.forgot.back">Back to sign in</a></p>
    </section></main>`,
})
export class ForgotPasswordComponent {
  email = '';
  sent = false;
  sending = false;
  problem = '';

  constructor(private http: HttpClient) {}

  async submit(): Promise<void> {
    this.email = this.email.trim();
    if (this.sending || !this.email) return;
    this.sending = true;
    this.problem = '';
    try {
      await firstValueFrom(this.http.post(`${environment.apiUrl}/auth/password/forgot`, { email: this.email }));
      this.sent = true;
    } catch (error) {
      this.problem = accountProblem(problemCode(error));
    } finally {
      this.sending = false;
    }
  }
}
