import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideMockStore } from '@ngrx/store/testing';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { OnboardingComponent } from './onboarding.component';

describe('OnboardingComponent', () => {
  it('takes the company from the session, so the link works in another browser', () => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      imports: [OnboardingComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting(), provideMockStore({ selectors: [{ selector: selectActiveCompany, value: { companyId: 'A' } as any }] })],
    });
    const c = TestBed.createComponent(OnboardingComponent).componentInstance;
    const http = TestBed.inject(HttpTestingController);
    c.ngOnInit();
    http.expectOne('/api/companies/A/sandbox/status').flush({ hasSandboxData: false });
    http.expectOne('/api/companies/A/billing').flush({ isTrial: true, trialEndsAt: '2027-01-05T00:00:00Z' });
    expect(c.trialEndsAt).toEqual(new Date('2027-01-05T00:00:00Z'));
  });
});
