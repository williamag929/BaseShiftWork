import { Component } from '@angular/core';

/** What deleting an account erases and what the company keeps. The same words signed in and on the public page. */
@Component({
  selector: 'app-deletion-facts',
  standalone: true,
  styleUrls: ['./account.css'],
  template: `
    <section aria-labelledby="erased">
      <h2 id="erased" i18n="@@account.delete.erased_title">What is erased</h2>
      <ul class="points">
        <li i18n="@@account.delete.erased.account">Your account, password and signed-in devices</li>
        <li i18n="@@account.delete.erased.contact">Your email, phone, address and PIN</li>
        <li i18n="@@account.delete.erased.photos">Your profile photo and the photos of your punches</li>
        <li i18n="@@account.delete.erased.places">Where your punches were made and from which device</li>
        <li i18n="@@account.delete.erased.documents">Your certifications and their files</li>
        <li i18n="@@account.delete.erased.reasons">The reasons written in your time off requests</li>
        <li i18n="@@account.delete.erased.typed">What you typed in your own words in clock-in questions</li>
      </ul>
    </section>
    <section aria-labelledby="kept">
      <h2 id="kept" i18n="@@account.delete.kept_title">What stays with your company</h2>
      <ul class="points">
        <li i18n="@@account.delete.kept.name">Your name and employee number</li>
        <li i18n="@@account.delete.kept.hours">The hours you worked, with their site, approvals and corrections: they are its payroll record</li>
        <li i18n="@@account.delete.kept.shifts">Your shifts and the time off you were paid</li>
        <li i18n="@@account.delete.kept.signatures">Your signatures on safety talks</li>
        <li i18n="@@account.delete.kept.answers">Your yes or no and multiple choice answers to clock-in questions, and the daily reports you took part in</li>
      </ul>
    </section>
  `,
})
export class DeletionFactsComponent {}
