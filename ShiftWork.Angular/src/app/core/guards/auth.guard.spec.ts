import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot, UrlTree, provideRouter } from '@angular/router';
import { provideMockStore } from '@ngrx/store/testing';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { SessionService } from '../services/session.service';
import { authGuard } from './auth.guard';

describe('authGuard', () => {
  async function ask(found: 'in' | 'out' | 'offline', options: { needsCompany?: boolean; company?: string; secondStep?: boolean } = {}) {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideMockStore({ selectors: [{ selector: selectActiveCompany, value: options.company ? ({ companyId: options.company } as any) : null }] }),
        { provide: SessionService, useValue: { restore: async () => found, needsSecondStep: () => !!options.secondStep } },
      ],
    });
    const route = { data: options.needsCompany ? { company: true } : {} } as unknown as ActivatedRouteSnapshot;
    const answer = await TestBed.inject(authGuard).canActivate(route, { url: '/dashboard/people' } as RouterStateSnapshot);
    return answer instanceof UrlTree ? TestBed.inject(Router).serializeUrl(answer) : answer;
  }

  for (const found of ['out', 'offline'] as const)
    it(`${found}: never shows the page, and remembers it`, async () => expect(await ask(found, { company: 'A' })).toBe('/auth/sign-in?next=%2Fdashboard%2Fpeople'));

  it('signed in: stays on the page after a reload', async () => expect(await ask('in', { needsCompany: true, company: 'A' })).toBe(true));
  it('pages about the person need no company', async () => expect(await ask('in')).toBe(true));
  it('asks which company first', async () => expect(await ask('in', { needsCompany: true })).toBe('/company-switch?next=%2Fdashboard%2Fpeople'));
  it('asks an Admin for the second step', async () =>
    expect(await ask('in', { needsCompany: true, company: 'A', secondStep: true })).toBe('/account/second-step?next=%2Fdashboard%2Fpeople'));
});
