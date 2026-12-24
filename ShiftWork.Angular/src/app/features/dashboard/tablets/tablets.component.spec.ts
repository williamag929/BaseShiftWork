import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import { TestBed } from '@angular/core/testing';
import { provideMockStore } from '@ngrx/store/testing';
import { ToastrService } from 'ngx-toastr';
import { of, throwError } from 'rxjs';
import { KioskDevice, KioskDeviceService } from 'src/app/core/services/kiosk-device.service';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { TabletsComponent } from './tablets.component';

describe('TabletsComponent', () => {
  const tablet = (over: Partial<KioskDevice> = {}): KioskDevice => ({
    kioskDeviceId: 1, name: 'Front door', status: 'active', createdAt: '2026-12-20T10:00:00Z', ...over,
  });
  let api: jasmine.SpyObj<KioskDeviceService>;

  function create(devices: KioskDevice[] = [tablet()], required = false) {
    api = jasmine.createSpyObj<KioskDeviceService>('KioskDeviceService', ['list', 'create', 'switchOff', 'getRequireKey', 'setRequireKey']);
    api.list.and.returnValue(of(devices));
    api.getRequireKey.and.returnValue(of({ required }));
    api.create.and.returnValue(of({ kioskDeviceId: 2, code: 'ABCD-EFGH', expiresAt: '2026-12-23T12:00:00Z' }));
    api.switchOff.and.returnValue(of(undefined));
    api.setRequireKey.and.returnValue(of(undefined));
    TestBed.configureTestingModule({
      imports: [TabletsComponent],
      providers: [
        { provide: KioskDeviceService, useValue: api },
        { provide: ToastrService, useValue: jasmine.createSpyObj('ToastrService', ['error', 'success']) },
        provideMockStore({ selectors: [{ selector: selectActiveCompany, value: { companyId: 'co-1' } }] }),
      ],
    });
    const fixture = TestBed.createComponent(TabletsComponent);
    fixture.detectChanges();
    return { fixture, component: fixture.componentInstance, el: fixture.nativeElement as HTMLElement };
  }

  it('lists the tablets of the active company', () => {
    const { el } = create([tablet({ locationName: 'Yard' })]);

    expect(api.list).toHaveBeenCalledWith('co-1');
    expect(el.textContent).toContain('Front door');
    expect(el.textContent).toContain('Yard');
    expect(el.textContent).toContain('Active');
  });

  it('warns about an active tablet that has not been seen for more than 3 days', () => {
    const ago = (days: number) => new Date(Date.now() - days * 24 * 60 * 60 * 1000).toISOString();
    const { el } = create([
      tablet({ kioskDeviceId: 1, name: 'Gate', lastSeenAt: ago(4) }),
      tablet({ kioskDeviceId: 2, name: 'Office', lastSeenAt: ago(2) }),
      tablet({ kioskDeviceId: 3, name: 'Old one', status: 'off', lastSeenAt: ago(30) }),
    ]);

    expect(el.querySelectorAll('[data-test="not-seen"]').length).toBe(1);
    expect(el.querySelector('[data-test="not-seen"]')!.closest('li')!.textContent).toContain('Gate');
  });

  it('shows the one-time code of a new tablet', () => {
    const { fixture, component, el } = create([]);

    component.name = '  Back door ';
    component.add();
    fixture.detectChanges();

    expect(api.create).toHaveBeenCalledWith('co-1', 'Back door');
    expect(el.textContent).toContain('ABCD-EFGH');
  });

  it('asks before switching a tablet off', () => {
    const { component } = create();
    const confirm = spyOn(TestBed.inject(ConfirmService), 'ask').and.returnValue(of(false));

    component.switchOff(tablet());
    expect(api.switchOff).not.toHaveBeenCalled();

    confirm.and.returnValue(of(true));
    component.switchOff(tablet());
    expect(api.switchOff).toHaveBeenCalledWith('co-1', 1);
  });

  it('asks before requiring activation, not before lifting it', () => {
    const { component } = create();
    const confirm = spyOn(TestBed.inject(ConfirmService), 'ask').and.returnValue(of(false));

    component.setRequired(true);
    expect(api.setRequireKey).not.toHaveBeenCalled();

    component.setRequired(false);
    expect(api.setRequireKey).toHaveBeenCalledWith('co-1', false);
    expect(confirm).toHaveBeenCalledTimes(1);
  });

  it('keeps the switch as it was when the server says no', () => {
    const { component } = create();
    spyOn(TestBed.inject(ConfirmService), 'ask').and.returnValue(of(true));
    api.setRequireKey.and.returnValue(throwError(() => new Error('no')));

    component.setRequired(true);

    expect(component.required).toBeFalse();
  });
});
