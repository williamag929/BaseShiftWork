import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { NO_ERRORS_SCHEMA } from '@angular/core';
import { ReactiveFormsModule } from '@angular/forms';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { provideMockStore } from '@ngrx/store/testing';
import { ToastrService } from 'ngx-toastr';
import { Observable, Subject, of, throwError } from 'rxjs';
import { People } from 'src/app/core/models/people.model';
import { DuplicatePersonError, EmployeeNumberError, PeopleService } from 'src/app/core/services/people.service';
import { InviteService } from 'src/app/core/services/invite.service';
import { RoleService } from 'src/app/core/services/role.service';
import { PlanLimitPromptService } from 'src/app/core/services/plan-limit-prompt.service';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { MatIconModule } from '@angular/material/icon';
import { LzButtonDirective, LzPageHeaderComponent, LzStatusChipComponent } from 'src/app/shared/ui';
import { PeopleComponent } from './people.component';
import { PermissionService } from 'src/app/core/services/permission.service';

describe('PeopleComponent (Loqzen design system)', () => {
  let fixture: ComponentFixture<PeopleComponent>;
  const company = { companyId: 'c1' };

  const person = (overrides: Partial<People> = {}): People => ({
    personId: 1,
    name: 'Ana Ruiz',
    companyId: 'c1',
    email: 'ana@example.com',
    status: 'Active',
    statusShiftWork: 'OnShift',
    ...overrides,
  });

  let peopleService: { getPeople: jasmine.Spy };
  let getRoles: jasmine.Spy;

  async function setup(people: People[], invite: { getInviteStatus: (...a: any[]) => any } = { getInviteStatus: () => of({ status: 'None' }) }, limited = false) {
    getRoles = jasmine.createSpy('getRoles').and.returnValue(of([]));
    peopleService = { getPeople: jasmine.createSpy('getPeople').and.returnValue(of(people)) };
    await TestBed.configureTestingModule({
      declarations: [PeopleComponent],
      imports: [ReactiveFormsModule, MatIconModule, LzButtonDirective, LzPageHeaderComponent, LzStatusChipComponent],
      schemas: [NO_ERRORS_SCHEMA],
      providers: [
        provideNoopAnimations(),
        provideMockStore({ selectors: [{ selector: selectActiveCompany, value: company }] }),
        { provide: PeopleService, useValue: peopleService },
        { provide: RoleService, useValue: { getRoles } },
        { provide: PermissionService, useValue: { limited, permissions$: of({}), hasPermission: () => true } },
        { provide: InviteService, useValue: invite },
        { provide: ToastrService, useValue: jasmine.createSpyObj('ToastrService', ['success', 'error', 'warning']) },
        { provide: PlanLimitPromptService, useValue: { handle: () => false } },
      ],
    }).compileComponents();
    fixture = TestBed.createComponent(PeopleComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  const el = () => fixture.nativeElement as HTMLElement;

  it('offers a member limited to some sites only the list', async () => {
    await setup([person()], undefined, true);

    expect(el().querySelectorAll('tbody tr').length).toBe(1);
    expect(el().querySelectorAll('tbody button').length).toBe(0);
    expect(el().querySelector('form')).toBeNull();
    expect(el().querySelectorAll('[variant="primary"]').length).toBe(0);
    expect(getRoles).not.toHaveBeenCalled();
  });

  it('tells a member limited to some sites what to do about somebody new', async () => {
    await setup([person()], undefined, true);
    expect(el().textContent).toContain('Somebody new? Ask the office to give them their first shift here.');
  });

  it('says nothing about somebody new to who sees every site', async () => {
    await setup([person()]);
    expect(el().textContent).not.toContain('Somebody new?');
  });

  it('uses lz-page-header titled People with one primary action', async () => {
    await setup([person()]);
    const header = el().querySelector('lz-page-header')!;
    expect(header.querySelector('h1')!.textContent).toContain('People');
    const primary = el().querySelectorAll('[variant="primary"]');
    fixture.componentInstance.openInviteDialog(person());
    fixture.detectChanges();
    expect(el().querySelectorAll('[role="dialog"] [variant="primary"]').length).toBe(1);
    expect(Array.from(primary).filter(b => !b.closest('[role="dialog"]')).length).toBe(1);
    expect(primary[0].textContent).toContain('Add person');
  });

  it('primary action resets the form for a new person', async () => {
    await setup([person()]);
    fixture.componentInstance.editPerson(person());
    (el().querySelector('[variant="primary"]') as HTMLButtonElement).click();
    expect(fixture.componentInstance.selectedPerson).toBeNull();
  });

  it('status column uses lz-status-chip', async () => {
    await setup([person(), person({ personId: 2, name: 'Bo Li', email: 'bo@example.com', statusShiftWork: 'OffShift' })]);
    const rows = el().querySelectorAll('tbody tr');
    const on = rows[0].querySelector('td:nth-child(4) lz-status-chip span')!;
    expect(on.classList.contains('bg-success-bg')).toBeTrue();
    expect(on.textContent).toContain('On shift');
    const off = rows[1].querySelector('td:nth-child(4) lz-status-chip span')!;
    expect(off.classList.contains('bg-neutral-bg')).toBeTrue();
    expect(off.textContent).toContain('Off shift');
  });

  it('table header cells are th with scope="col"', async () => {
    await setup([person()]);
    const ths = el().querySelectorAll('thead th');
    expect(ths.length).toBeGreaterThan(0);
    ths.forEach(th => expect(th.getAttribute('scope')).toBe('col'));
  });

  it('row action button has an accessible name', async () => {
    await setup([person()]);
    expect(el().querySelector('[aria-label="Edit Ana Ruiz"]')).not.toBeNull();
  });

  it('search filters rows by name or email', async () => {
    await setup([person(), person({ personId: 2, name: 'Bo Li', email: 'bo@example.com' })]);
    const input = el().querySelector('input[type="search"]') as HTMLInputElement;
    input.value = 'bo li';
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(el().querySelectorAll('tbody tr').length).toBe(1);
    expect(el().querySelector('tbody')!.textContent).toContain('Bo Li');
  });

  it('loads up to 1000 people', async () => {
    await setup([person()]);
    expect(peopleService.getPeople).toHaveBeenCalledWith('c1', 1, 1000);
  });

  it('status filter narrows rows', async () => {
    await setup([person(), person({ personId: 2, name: 'Bo Li', email: 'bo@example.com', status: 'Inactive' })]);
    const select = el().querySelector('select[aria-label="Status"]') as HTMLSelectElement;
    select.value = 'Inactive';
    select.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(el().querySelectorAll('tbody tr').length).toBe(1);
    expect(el().querySelector('tbody')!.textContent).toContain('Bo Li');
  });

  it('shows the On shift chip for OnShift:Late and no chip for a missing status', async () => {
    await setup([person({ statusShiftWork: 'OnShift:Late' }), person({ personId: 2, name: 'Bo Li', email: 'bo@example.com', statusShiftWork: undefined })]);
    const rows = el().querySelectorAll('tbody tr');
    expect(rows[0].querySelector('td:nth-child(4) lz-status-chip')!.textContent).toContain('On shift');
    expect(rows[1].querySelector('td:nth-child(4) lz-status-chip')).toBeNull();
  });

  it('shows a no-match message when the filter excludes everyone', async () => {
    await setup([person()]);
    const input = el().querySelector('input[type="search"]') as HTMLInputElement;
    input.value = 'zzz';
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(el().textContent).toContain('No people match your search');
    expect(el().textContent).not.toContain('Create your first team member');
  });

  it('caps concurrent invite-status requests at 6 and still records every result', async () => {
    const pending: Subject<any>[] = [];
    let inFlight = 0;
    let maxInFlight = 0;
    const getInviteStatus = jasmine.createSpy('getInviteStatus').and.callFake(() => {
      const subject = new Subject<any>();
      pending.push(subject);
      return new Observable<any>(observer => {
        inFlight++;
        maxInFlight = Math.max(maxInFlight, inFlight);
        const sub = subject.subscribe(observer);
        return () => {
          inFlight--;
          sub.unsubscribe();
        };
      });
    });
    const people = Array.from({ length: 10 }, (_, i) => person({ personId: i + 1, name: `P${i + 1}`, email: `p${i + 1}@example.com` }));
    await setup(people, { getInviteStatus });
    expect(inFlight).toBe(6);
    let next: Subject<any> | undefined;
    while ((next = pending.shift())) {
      next.next({ status: 'Pending' });
      next.complete();
    }
    expect(maxInFlight).toBe(6);
    expect(getInviteStatus).toHaveBeenCalledTimes(10);
    expect(fixture.componentInstance.getInviteStatus(10)?.status).toBe('Pending');
  });

  describe('adding somebody who is already there', () => {
    const add = async (field: 'email' | 'phone') => {
      await setup([person({ name: 'Rosa', phoneNumber: '+1 (305) 555-0100' })]);
      const component = fixture.componentInstance;
      const create = jasmine.createSpy('createPerson').and.returnValues(throwError(() => new DuplicatePersonError(field)), of(person({ personId: 2 })));
      (peopleService as any).createPerson = create;
      component.selectedPerson = null;
      component.personForm.patchValue({ name: 'Luis', email: 'luis@example.com', phoneNumber: '305 555 0100', address: '1 Main', city: 'Miami', state: 'FL' });
      component.savePerson();
      return create;
    };
    const toastr = () => TestBed.inject(ToastrService) as jasmine.SpyObj<ToastrService>;

    it('refuses a taken email with its own message', async () => {
      const create = await add('email');
      expect(toastr().error).toHaveBeenCalledWith('There is already a person with that email.');
      expect(create).toHaveBeenCalledTimes(1);
    });

    it('says when the person with that email is inactive', async () => {
      await setup([]);
      const component = fixture.componentInstance;
      (peopleService as any).createPerson = () => throwError(() => new DuplicatePersonError('email', true));
      component.selectedPerson = null;
      component.personForm.patchValue({ name: 'Luis', email: 'luis@example.com', address: '1 Main', city: 'Miami', state: 'FL' });
      component.savePerson();
      expect(toastr().error).toHaveBeenCalledWith('An inactive person has that email. Reactivate them instead.');
    });

    it('asks about a shared phone, naming who has it, and adds anyway when accepted', async () => {
      const ask = spyOn(ConfirmService.prototype, 'ask').and.returnValue(of(true));
      const create = await add('phone');
      expect(ask).toHaveBeenCalledWith(jasmine.objectContaining({ message: 'Rosa already has that phone. Add this person anyway?' }));
      expect(create.calls.mostRecent().args[2]).toBeTrue();
    });

    it('adds nothing when the question is refused', async () => {
      spyOn(ConfirmService.prototype, 'ask').and.returnValue(of(false));
      const create = await add('phone');
      expect(create).toHaveBeenCalledTimes(1);
    });
  });

  it('has a field for the number payroll knows the person by', async () => {
    await setup([person()]);
    expect(el().querySelector('input[formControlName="employeeNumber"]')).not.toBeNull();
  });

  it('says why an employee number was refused', async () => {
    await setup([person()]);
    const toastr = TestBed.inject(ToastrService) as jasmine.SpyObj<ToastrService>;
    const component = fixture.componentInstance as any;

    component.explain(new EmployeeNumberError('taken'));
    component.explain(new EmployeeNumberError('invalid'));
    component.explain(new EmployeeNumberError('taken', true));

    expect(toastr.error.calls.allArgs().map(a => a[0])).toEqual([
      'Somebody else in the company has that employee number.',
      'An employee number has up to 32 characters and cannot start with =, +, - or @.',
      'An inactive person has that employee number. Reactivate them, or use another number.',
    ]);
  });
});
