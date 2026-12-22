import { Routes } from '@angular/router';
import { AccountComponent } from './account.component';
import { SecondStepComponent } from './second-step.component';

export const accountRoutes: Routes = [
  { path: '', component: AccountComponent },
  { path: 'second-step', component: SecondStepComponent, canDeactivate: [(page: SecondStepComponent) => page.canLeave()] },
];
