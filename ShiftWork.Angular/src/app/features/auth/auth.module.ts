import { LzLogoComponent } from 'src/app/shared/ui';
import { NgModule } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule, Routes } from '@angular/router';
import { ReactiveFormsModule } from '@angular/forms';

import { SignInComponent } from './sign-in/sign-in.component';
import { SignUpComponent } from './sign-up/sign-up.component';
import { ForgotPasswordComponent } from './forgot-password/forgot-password.component';
import { VerifyEmailComponent } from './verify-email/verify-email.component';
import { AcceptInviteComponent } from './accept-invite/accept-invite.component';
import { AccountLinkComponent, hasToken } from './account-link/account-link.component';

const routes: Routes = [
  { path: 'sign-in', component: SignInComponent },
  { path: 'sign-up', redirectTo: 'sign-in', pathMatch: 'full' },
  { path: 'forgot-password', component: ForgotPasswordComponent },
  { path: 'verify-email', component: AccountLinkComponent, data: { kind: 'verify' }, canMatch: [hasToken] },
  { path: 'verify-email', component: VerifyEmailComponent },
  { path: 'reset-password', component: AccountLinkComponent, data: { kind: 'reset' } },
  { path: 'create-password', component: AccountLinkComponent, data: { kind: 'create' } },
  { path: 'invitation', component: AccountLinkComponent, data: { kind: 'invitation' } },
  { path: 'accept-invite', component: AcceptInviteComponent },
];

@NgModule({
  declarations: [
    SignInComponent,
    SignUpComponent,
    ForgotPasswordComponent,
    VerifyEmailComponent,
    AcceptInviteComponent
  ],
  imports: [
    LzLogoComponent,
    CommonModule,
    ReactiveFormsModule,
    RouterModule.forChild(routes),
    ReactiveFormsModule
  ]
})
export class AuthModule { }
