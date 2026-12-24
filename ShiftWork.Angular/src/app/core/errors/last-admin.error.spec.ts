import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { FormBuilder } from '@angular/forms';
import { of } from 'rxjs';
import { CompanyUsersAdminComponent } from 'src/app/features/admin/components/company-users-admin/company-users-admin.component';
import { PeopleComponent } from 'src/app/features/dashboard/people/people.component';
import { ManageCompaniesComponent } from 'src/app/features/general/manage-companies/manage-companies.component';
import { CompanyUsersService } from '../services/company-users.service';
import { PeopleService } from '../services/people.service';

describe('the last administrator', () => {
  const SENTENCE = 'This is the only administrator who can sign in. Give somebody else the Admin role first.';
  const member: any = { companyUserId: 'cu1', email: 'ana@x.com', isActive: true };
  let http: HttpTestingController;
  let toastr: jasmine.SpyObj<any>;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    toastr = jasmine.createSpyObj('ToastrService', ['success', 'error', 'warning']);
  });

  const refuse = () => http.expectOne(() => true).flush({ code: 'last_admin', message: 'server words' }, { status: 409, statusText: 'Conflict' });
  const users = () => TestBed.inject(CompanyUsersService);

  it('company users: says why the account was not deactivated', () => {
    const component = TestBed.runInInjectionContext(() => new CompanyUsersAdminComponent(users(), {} as any, toastr));
    component.selectedCompanyId = 'c1';
    component.toggleActive({ ...member });
    refuse();
    expect(toastr.error).toHaveBeenCalledOnceWith(SENTENCE);
  });

  it('companies: says why the member was not deactivated or removed', () => {
    const component = TestBed.runInInjectionContext(() => new ManageCompaniesComponent({} as any, {} as any, users(), {} as any, toastr));
    component.selectedCompany = { companyId: 'c1', name: 'Obra' } as any;
    component.toggleActive({ ...member });
    refuse();
    component.removeUserFromCompany({ ...member });
    refuse();
    expect(toastr.error.calls.allArgs()).toEqual([[SENTENCE], [SENTENCE]]);
  });

  it('people: says why the person was not made inactive', () => {
    const store: any = { select: () => of({ companyId: 'c1' }) };
    const component = TestBed.runInInjectionContext(() => new PeopleComponent(TestBed.inject(PeopleService), {} as any, {} as any, new FormBuilder(), toastr, store, { handle: () => false } as any, {} as any));
    component.selectedPerson = { personId: 5, companyId: 'c1', name: 'Ana', email: 'ana@x.com', status: 'Active' } as any;
    component.personForm = new FormBuilder().group({ status: 'Inactive' });
    component.savePerson();
    refuse();
    expect(toastr.error).toHaveBeenCalledOnceWith(SENTENCE);
  });
});
