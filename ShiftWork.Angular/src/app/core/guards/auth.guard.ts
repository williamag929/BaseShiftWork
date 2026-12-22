import { Injectable } from '@angular/core';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot, UrlTree } from '@angular/router';
import { Store } from '@ngrx/store';
import { firstValueFrom } from 'rxjs';
import { AppState } from 'src/app/store/app.state';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { SessionService } from '../services/session.service';

/** Only for people signed in. With `data: { company: true }`, also only with a company chosen that they may open. */
@Injectable({ providedIn: 'root' })
export class authGuard {
  constructor(private session: SessionService, private store: Store<AppState>, private router: Router) {}

  async canActivate(route: ActivatedRouteSnapshot, state: RouterStateSnapshot): Promise<boolean | UrlTree> {
    const to = (path: string) => this.router.createUrlTree([path], { queryParams: { next: state.url } });
    if (await this.session.restore() !== 'in') return to('/auth/sign-in');
    if (!route.data['company']) return true;

    const company = await firstValueFrom(this.store.select(selectActiveCompany));
    if (!company) return to('/company-switch');
    return this.session.needsSecondStep(company.companyId) ? to('/account/second-step') : true;
  }
}
