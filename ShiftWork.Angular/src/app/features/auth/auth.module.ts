import { CommonModule } from '@angular/common';
import { NgModule } from '@angular/core';
import { ReactiveFormsModule } from '@angular/forms';
import { RouterModule, Routes } from '@angular/router';
import { LzLogoComponent } from 'src/app/shared/ui';
import { AcceptInviteComponent } from './accept-invite/accept-invite.component';
import { AccountLinkComponent } from './account-link/account-link.component';
import { ForgotPasswordComponent } from './forgot-password/forgot-password.component';
import { SignInComponent } from './sign-in/sign-in.component';

const routes: Routes = [
  { path: 'sign-in', component: SignInComponent },
  { path: 'sign-up', redirectTo: '/register', pathMatch: 'full' },
  { path: 'forgot-password', component: ForgotPasswordComponent },
  { path: 'verify-email', component: AccountLinkComponent, data: { kind: 'verify' } },
  { path: 'reset-password', component: AccountLinkComponent, data: { kind: 'reset' } },
  { path: 'create-password', component: AccountLinkComponent, data: { kind: 'create' } },
  { path: 'invitation', component: AccountLinkComponent, data: { kind: 'invitation' } },
  // Links sent before own accounts.
  { path: 'accept-invite', component: AcceptInviteComponent },
];

@NgModule({
  declarations: [AcceptInviteComponent],
  imports: [LzLogoComponent, CommonModule, ReactiveFormsModule, RouterModule.forChild(routes)],
})
export class AuthModule { }
