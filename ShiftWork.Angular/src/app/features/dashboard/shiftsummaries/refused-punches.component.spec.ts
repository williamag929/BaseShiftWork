import { TestBed } from '@angular/core/testing';
import { ToastrService } from 'ngx-toastr';
import { of, throwError } from 'rxjs';
import { KioskDeviceService, RefusedPunch } from 'src/app/core/services/kiosk-device.service';
import { PermissionService } from 'src/app/core/services/permission.service';
import { RefusedPunchesComponent } from './refused-punches.component';

describe('RefusedPunchesComponent', () => {
  const punch: RefusedPunch = {
    kioskRefusedPunchId: 4, personId: 7, personName: 'Ana', eventType: 'clockin', reason: 'wrong_pin',
    eventDate: '2026-12-23T13:05:00Z', localTime: '2026-12-23T08:05', locationName: 'Yard',
  };
  let api: jasmine.SpyObj<KioskDeviceService>;

  function create(list = of([punch]), canReview = true) {
    api = jasmine.createSpyObj<KioskDeviceService>('KioskDeviceService', ['refusedPunches', 'markReviewed']);
    api.refusedPunches.and.returnValue(list);
    api.markReviewed.and.returnValue(of(undefined));
    TestBed.configureTestingModule({
      imports: [RefusedPunchesComponent],
      providers: [
        { provide: KioskDeviceService, useValue: api },
        { provide: PermissionService, useValue: { hasPermission: () => canReview } },
        { provide: ToastrService, useValue: jasmine.createSpyObj('ToastrService', ['error']) },
      ],
    });
    const fixture = TestBed.createComponent(RefusedPunchesComponent);
    fixture.componentRef.setInput('companyId', 'co-1');
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement };
  }

  it('shows who tried to clock, when at the site, where and why it was not accepted', () => {
    const { el } = create();

    expect(api.refusedPunches).toHaveBeenCalledWith('co-1');
    for (const text of ['Ana', 'Clock in', '8:05', 'Yard', 'Wrong PIN']) expect(el.textContent).toContain(text);
  });

  it('takes a punch off the list once the office has looked at it', () => {
    const { fixture, el } = create();

    (el.querySelector('[data-test="reviewed"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(api.markReviewed).toHaveBeenCalledWith('co-1', 4);
    expect(el.textContent).not.toContain('Ana');
  });

  it('is not there when nothing was refused, or the person may not see it', () => {
    expect(create(of([])).el.textContent!.trim()).toBe('');
    TestBed.resetTestingModule();
    expect(create(throwError(() => new Error('403'))).el.textContent!.trim()).toBe('');
  });

  it('offers no button to who may not correct hours', () => {
    expect(create(of([punch]), false).el.querySelector('[data-test="reviewed"]')).toBeNull();
  });
});
