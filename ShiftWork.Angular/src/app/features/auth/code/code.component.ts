import { Component, EventEmitter, Input, Output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { SessionService } from 'src/app/core/services/session.service';
import { accountProblem, problemCode } from 'src/app/core/utils/account-problem';
import { LzButtonDirective } from 'src/app/shared/ui';

/** The second step of signing in: the password was right and a code is still needed. */
@Component({
  selector: 'app-sign-in-code',
  standalone: true,
  imports: [FormsModule, LzButtonDirective],
  styleUrls: ['../account-card.css'],
  template: `
    <h1 i18n="@@auth.code.title">Enter your code</h1>
    <p i18n="@@auth.code.text">Open your authenticator app and type the 6 digits for Loqzen.</p>
    <form (ngSubmit)="submit()">
      <label for="code" i18n="@@auth.code.label">Code</label>
      <input id="code" class="code" name="code" [(ngModel)]="code" autocomplete="one-time-code" autocapitalize="off" spellcheck="false" autofocus required aria-describedby="code-hint code-problem" />
      <p id="code-hint" class="hint" i18n="@@auth.code.recovery">Lost that phone? Type one of your recovery codes.</p>
      <p id="code-problem" class="problem" role="alert">{{ problem }}</p>
      <button lzButton variant="primary" type="submit" [disabled]="sending || !code.trim()" i18n="@@auth.login.title">Sign In</button>
    </form>`,
})
export class SignInCodeComponent {
  @Input({ required: true }) ticket = '';
  @Output() done = new EventEmitter<void>();
  /** Too late: the password again. */
  @Output() expired = new EventEmitter<string>();
  code = '';
  problem = '';
  sending = false;

  constructor(private session: SessionService) {}

  async submit(): Promise<void> {
    if (this.sending || !this.code.trim()) return;
    this.sending = true;
    this.problem = '';
    try {
      await this.session.signInCode(this.ticket, this.code.trim());
      this.done.emit();
    } catch (error) {
      const code = problemCode(error);
      if (code === 'ticket_expired') this.expired.emit(accountProblem(code));
      else this.problem = accountProblem(code);
    } finally {
      this.sending = false;
    }
  }
}
