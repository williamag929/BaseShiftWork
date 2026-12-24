import { Routes } from '@angular/router';
import { AccountComponent } from './account.component';
import { DeleteAccountComponent } from './delete-account.component';
import { SecondStepComponent } from './second-step.component';

export const accountRoutes: Routes = [
  { path: '', component: AccountComponent },
  { path: 'delete', component: DeleteAccountComponent },
  { path: 'second-step', component: SecondStepComponent, canDeactivate: [(page: SecondStepComponent) => page.canLeave()] },
];
