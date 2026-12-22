import { HttpClient } from '@angular/common/http';
import { Component, Input } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { accountProblem, problemCode } from 'src/app/core/utils/account-problem';
import { LzButtonDirective } from 'src/app/shared/ui';
import { environment } from 'src/environments/environment';

@Component({
  selector: 'app-resend-email',
  standalone: true,
  imports: [LzButtonDirective],
  styleUrls: ['./account.css'],
  template: `
    <section>
      <p i18n="@@account.unverified">Your email isn't confirmed.</p>
      <p role="status">@if (sent) { <ng-container i18n="@@account.resent">Link sent to {{ email }}. Open it, and then come back here.</ng-container> }</p>
      <p class="problem" role="alert">{{ problem }}</p>
      <button lzButton type="button" [disabled]="sending || sent" (click)="send()" i18n="@@account.resend">Send the link again</button>
    </section>`,
})
export class ResendEmailComponent {
  @Input({ required: true }) email = '';
  sent = false;
  sending = false;
  problem = '';

  constructor(private http: HttpClient) {}

  async send(): Promise<void> {
    this.sending = true;
    this.problem = '';
    try {
      await firstValueFrom(this.http.post(`${environment.apiUrl}/auth/email/resend`, { email: this.email }));
      this.sent = true;
    } catch (error) {
      this.problem = accountProblem(problemCode(error));
    } finally {
      this.sending = false;
    }
  }
}
