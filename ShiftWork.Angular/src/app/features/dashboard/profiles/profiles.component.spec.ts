import { TestBed } from '@angular/core/testing';
import { NO_ERRORS_SCHEMA } from '@angular/core';
import { ReactiveFormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { provideMockStore } from '@ngrx/store/testing';
import { ToastrService } from 'ngx-toastr';
import { of } from 'rxjs';
import { Role } from 'src/app/core/models/role.model';
import { CompanyUserProfileService } from 'src/app/core/services/company-user-profile.service';
import { PeopleService } from 'src/app/core/services/people.service';
import { RoleService } from 'src/app/core/services/role.service';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { ProfilesComponent } from './profiles.component';

describe('ProfilesComponent saving a role', () => {
  let roles: jasmine.SpyObj<RoleService>;

  function create() {
    roles = jasmine.createSpyObj<RoleService>('RoleService', ['getRoles', 'createRole', 'updateRole']);
    roles.getRoles.and.returnValue(of([]));
    roles.createRole.and.callFake((_c: string, role: Role) => of({ ...role, roleId: 9 }));
    roles.updateRole.and.callFake((_c: string, _id: number, role: Role) => of(role));
    TestBed.configureTestingModule({
      declarations: [ProfilesComponent],
      imports: [ReactiveFormsModule],
      schemas: [NO_ERRORS_SCHEMA],
      providers: [
        { provide: RoleService, useValue: roles },
        { provide: PeopleService, useValue: { getPeople: () => of([]) } },
        { provide: CompanyUserProfileService, useValue: {} },
        { provide: ToastrService, useValue: jasmine.createSpyObj('ToastrService', ['success', 'error', 'info']) },
        { provide: Router, useValue: jasmine.createSpyObj('Router', ['navigate']) },
        provideMockStore({ selectors: [{ selector: selectActiveCompany, value: { companyId: 'co-1' } }] }),
      ],
    });
    const fixture = TestBed.createComponent(ProfilesComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  it('says it knows about "every site" when it changes a role', () => {
    const component = create();
    component.editRole({ roleId: 4, name: 'Foreman', description: 'd', status: 'Active', companyId: 'co-1', permissions: ['people.read'] });
    component.saveRole();

    expect(roles.updateRole.calls.mostRecent().args[2]).toEqual(jasmine.objectContaining({ knowsAllSites: true, permissions: ['people.read'] } as Partial<Role>));
  });

  it('creates a role and its permissions in one request', () => {
    const component = create();
    component.roleForm.patchValue({ name: 'Foreman', description: 'd' });
    component.saveRole();

    expect(roles.createRole).toHaveBeenCalledTimes(1);
    expect(roles.createRole.calls.mostRecent().args[1]).toEqual(jasmine.objectContaining({ knowsAllSites: true, knowsShiftOffers: true, permissions: ['locations.all', 'shift-offers.respond'] } as Partial<Role>));
    expect(roles.updateRole).not.toHaveBeenCalled();
    expect(component.roles.map(r => r.roleId)).toEqual([9]);
  });

  it('tells the two kiosk permissions apart', () => {
    const component = create();
    expect(component.getPermissionLabel('kiosk.admin')).toBe('Manage kiosk');
    expect(component.getPermissionLabel('kiosk.devices.manage')).toBe('Manage tablets');
  });
});
