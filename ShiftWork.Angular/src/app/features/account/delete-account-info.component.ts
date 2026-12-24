import { Component } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { LzButtonDirective } from 'src/app/shared/ui';
import { DeletionFactsComponent } from './deletion-facts.component';

/** Public, without signing in: the app stores ask for an address that says how to delete an account. */
@Component({
  selector: 'app-delete-account-info',
  standalone: true,
  imports: [RouterLink, LzButtonDirective, DeletionFactsComponent],
  styleUrls: ['./account.css'],
  template: `
    <main class="page">
      <h1 i18n="@@account.delete.public.title">Delete your Loqzen account</h1>
      @if (done) {
        <p class="reason" role="status" i18n="@@account.delete.public.done">Your account was deleted.</p>
      }
      <section aria-labelledby="how">
        <h2 id="how" i18n="@@account.delete.public.how">How to delete your account</h2>
        <p i18n="@@account.delete.public.phone">In the Loqzen app on your phone: Profile, then Account and security, then Delete account.</p>
        <p i18n="@@account.delete.public.web">On the web: sign in, open Account and security, then Delete account. If you forgot your password, use “Forgot password” on the sign-in page first.</p>
        <p i18n="@@account.delete.public.blocked">Before deleting, you must be clocked out. If you are the only administrator of a company that other people use, make somebody else an administrator first.</p>
        <p i18n="@@account.delete.public.alone">If you are the only person in your company, deleting your account also closes the company and cancels its subscription.</p>
        @if (!done) {
          <a lzButton variant="primary" routerLink="/account/delete" i18n="@@account.delete.public.sign_in">Sign in to delete my account</a>
        }
      </section>
      <app-deletion-facts></app-deletion-facts>
    </main>
  `,
})
export class DeleteAccountInfoComponent {
  readonly done: boolean;

  constructor(route: ActivatedRoute) { this.done = !!route.snapshot.queryParamMap.get('done'); }
}
