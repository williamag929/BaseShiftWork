import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideMockStore } from '@ngrx/store/testing';
import { ToastrService } from 'ngx-toastr';
import { BehaviorSubject } from 'rxjs';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { AuthService } from './auth.service';
import { SessionService } from './session.service';

describe('AuthService', () => {
  let http: HttpTestingController;
  let toastr: jasmine.SpyObj<ToastrService>;
  const signOut = jasmine.createSpy('signOut');

  function make(companies: object[]) {
    toastr = jasmine.createSpyObj('ToastrService', ['error']);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(), provideHttpClientTesting(), { provide: ToastrService, useValue: toastr },
        provideMockStore({ selectors: [{ selector: selectActiveCompany, value: { companyId: 'A' } as any }] }),
        { provide: SessionService, useValue: { me$: new BehaviorSubject({ email: 'ana@x.com', companies }), signOut } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    return TestBed.inject(AuthService);
  }

  it('finds the employee by the record of the account, never by the email', () => {
    let user: any;
    make([{ companyId: 'B', personId: 9 }, { companyId: 'A', personId: 7 }]).user$.subscribe((u) => (user = u));
    http.expectOne((r) => r.url.toLowerCase() === '/api/companies/a/people/7').flush({ personId: 7 });
    expect(user.personId).toBe(7);
  });

  it('works for somebody without an employee record, or who may not read it', () => {
    const seen: any[] = [];
    make([{ companyId: 'A', personId: null }]).user$.subscribe((u) => seen.push(u));
    expect(seen).toEqual([null]);
    TestBed.resetTestingModule();
    make([{ companyId: 'A', personId: 7 }]).user$.subscribe((u) => seen.push(u));
    http.expectOne(() => true).flush(null, { status: 403, statusText: 'x' });
    expect(seen).toEqual([null, null]);
  });

  it('says so when signing out failed', async () => {
    signOut.and.rejectWith(new Error('offline'));
    await make([]).signOut();
    expect(toastr.error).toHaveBeenCalled();
  });
});
