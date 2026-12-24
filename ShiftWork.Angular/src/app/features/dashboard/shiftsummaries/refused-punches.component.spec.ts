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

  const page = (items: RefusedPunch[], total = items.length) => of({ items, total });

  function create(list = page([punch]), canReview = true) {
    api = jasmine.createSpyObj<KioskDeviceService>('KioskDeviceService', ['refusedPunches', 'markReviewed', 'acceptRefused']);
    api.refusedPunches.and.returnValue(list);
    api.markReviewed.and.returnValue(of(undefined));
    api.acceptRefused.and.returnValue(of(undefined));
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

    expect(api.refusedPunches).toHaveBeenCalledWith('co-1', 1);
    for (const text of ['Ana', 'Clock in', '8:05', 'Yard', 'Wrong PIN']) expect(el.textContent).toContain(text);
  });

  it('says when the person is not active', () => {
    const { el } = create(page([{ ...punch, reason: 'inactive' }]));

    expect(el.textContent).toContain('The person is not active');
  });

  it('names a break as a break', () => {
    const { el } = create(page([{ ...punch, eventType: 'break_start' }, { ...punch, kioskRefusedPunchId: 5, eventType: 'break_end' }]));

    expect(el.textContent).toContain('Break starts');
    expect(el.textContent).toContain('Break ends');
    expect(el.textContent).not.toContain('Clock out');
  });

  it('takes a punch off the list once the office has looked at it', () => {
    const { fixture, el } = create();

    (el.querySelector('[data-test="reviewed"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(api.markReviewed).toHaveBeenCalledWith('co-1', 4);
    expect(el.textContent).not.toContain('Ana');
  });

  it('accepts a punch as worked time and takes it off the list', () => {
    const { fixture, el } = create();

    (el.querySelector('[data-test="accept"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(api.acceptRefused).toHaveBeenCalledWith('co-1', 4, jasmine.any(String));
    expect(el.textContent).not.toContain('Ana');
  });

  it('shows the next page when there are more', () => {
    const { fixture, el } = create(page([punch], 2));
    api.refusedPunches.and.returnValue(page([{ ...punch, kioskRefusedPunchId: 5, personName: 'Ben' }], 2));

    (el.querySelector('[data-test="more"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(api.refusedPunches).toHaveBeenCalledWith('co-1', 2);
    expect(el.textContent).toContain('Ana');
    expect(el.textContent).toContain('Ben');
    expect(el.querySelector('[data-test="more"]')).toBeNull();
  });

  it('is not there when nothing was refused, or the person may not see it', () => {
    expect(create(page([])).el.textContent!.trim()).toBe('');
    TestBed.resetTestingModule();
    expect(create(throwError(() => new Error('403'))).el.textContent!.trim()).toBe('');
  });

  it('offers no button to who may not correct hours', () => {
    expect(create(page([punch]), false).el.querySelector('[data-test="reviewed"]')).toBeNull();
  });

  it('says whether it came from a phone, how late it arrived and why', () => {
    const { el } = create(page([
      { ...punch, source: 'phone', arrivedLateHours: 5, reason: 'nfc_required' },
      { ...punch, kioskRefusedPunchId: 5, source: 'tablet', arrivedLateHours: 0, reason: 'already_in' },
    ]));

    for (const text of ['Phone', 'received 5 h after it was made', 'The site asks for its NFC tag', 'Tablet', 'Was already clocked in']) expect(el.textContent).toContain(text);
    expect(el.textContent).not.toContain('received 0');
  });

  for (const [code, says] of [['long', 'longer than 16 hours'], ['overnight', 'past midnight that the schedule did not plan']]) {
    it(`asks before accepting a punch that would make a doubtful shift (${code})`, () => {
      const { fixture, el } = create();
      const click = (test: string) => { (el.querySelector(`[data-test="${test}"]`) as HTMLButtonElement).click(); fixture.detectChanges(); };
      api.acceptRefused.and.returnValue(throwError(() => ({ status: 409, error: { code } })));

      click('accept');
      expect(el.textContent).toContain(says);
      expect(el.querySelector('[data-test="accept"]')).toBeNull();
      click('confirm-no');
      expect(el.textContent).not.toContain(says);
      expect(api.acceptRefused.calls.count()).toBe(1);

      click('accept');
      api.acceptRefused.and.returnValue(of(undefined));
      click('confirm-yes');
      expect(api.acceptRefused.calls.mostRecent().args).toEqual(['co-1', 4, 'Accepted tablet punch', true]);
      expect(el.textContent).not.toContain('Ana');
    });
  }

  it('records where an accepted punch came from', () => {
    const { el } = create(page([{ ...punch, source: 'phone' }]));

    (el.querySelector('[data-test="accept"]') as HTMLButtonElement).click();

    expect(api.acceptRefused).toHaveBeenCalledWith('co-1', 4, 'Accepted phone punch');
  });
});
