import { NgModule } from '@angular/core';
import { RouterModule, Routes } from '@angular/router';
import { RegistrationComponent } from './registration.component';
import { CheckEmailComponent } from './check-email.component';

const routes: Routes = [
  { path: '', component: RegistrationComponent },
  { path: 'verify', component: CheckEmailComponent }
];

@NgModule({
  imports: [RouterModule.forChild(routes)],
  exports: [RouterModule]
})
export class RegistrationRoutingModule {}
