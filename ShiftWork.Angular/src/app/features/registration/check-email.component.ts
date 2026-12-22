import { Component, OnDestroy, OnInit } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { RegistrationService } from 'src/app/core/services/registration.service';
import { accountProblem, problemCode } from 'src/app/core/utils/account-problem';
import { LzButtonDirective, LzLogoComponent } from 'src/app/shared/ui';

const WAIT = 60;

/** After signing up. The same page whether the address already had an account or not. */
@Component({
  selector: 'app-check-email',
  standalone: true,
  imports: [RouterLink, LzButtonDirective, LzLogoComponent],
  styleUrls: ['../auth/account-card.css'],
  template: `
    <main class="page"><section class="card">
      <lz-logo class="logo" [size]="48"></lz-logo>
      <h1 i18n="@@registration.verify_title">Check your email</h1>
      <p i18n="@@registration.check_text">We sent a link to {{ email }}. Open it to choose your password and start.</p>
      <p class="problem" role="alert">{{ problem }}</p>
      <button lzButton class="wide" type="button" [disabled]="wait > 0" (click)="resend()">
        @if (wait > 0) { <ng-container i18n="@@registration.resend_wait">Send it again in {{ wait }} s</ng-container> }
        @else { <ng-container i18n="@@registration.resend">Send it again</ng-container> }
      </button>
      <p class="links"><a routerLink="/register" i18n="@@registration.other_email">Use another email</a></p>
    </section></main>`,
})
export class CheckEmailComponent implements OnInit, OnDestroy {
  email = '';
  wait = 0;
  problem = '';
  private timer?: ReturnType<typeof setInterval>;

  constructor(private registration: RegistrationService, private router: Router) {}

  ngOnInit(): void {
    this.email = history.state?.email ?? '';
    if (!this.email) { void this.router.navigate(['/register']); return; }
    this.count();
  }

  ngOnDestroy(): void { clearInterval(this.timer); }

  async resend(): Promise<void> {
    if (this.wait > 0) return;
    this.problem = '';
    this.count();
    try {
      await firstValueFrom(this.registration.resend(this.email));
    } catch (error) {
      this.problem = accountProblem(problemCode(error));
    }
  }

  private count(): void {
    clearInterval(this.timer);
    this.wait = WAIT;
    this.timer = setInterval(() => { if (--this.wait <= 0) clearInterval(this.timer); }, 1000);
  }
}
