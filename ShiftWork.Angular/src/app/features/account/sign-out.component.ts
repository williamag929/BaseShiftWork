import { Component } from '@angular/core';
import { AuthService } from 'src/app/core/services/auth.service';
import { LzButtonDirective } from 'src/app/shared/ui';

/** For the pages outside the dashboard menu, so nobody is left without a way out. */
@Component({
  selector: 'app-sign-out',
  standalone: true,
  imports: [LzButtonDirective],
  template: `<button lzButton variant="quiet" type="button" (click)="auth.signOut()" i18n="@@nav.account.logout">Log out</button>`,
})
export class SignOutComponent {
  constructor(readonly auth: AuthService) {}
}
