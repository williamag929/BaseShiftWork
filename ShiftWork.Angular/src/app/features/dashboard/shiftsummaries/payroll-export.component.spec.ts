import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { PayrollExportService, PayrollPreview } from 'src/app/core/services/payroll-export.service';
import { PayrollChoice, PayrollExportComponent } from './payroll-export.component';

describe('PayrollExportComponent', () => {
  let fixture: ComponentFixture<PayrollExportComponent>;
  let service: jasmine.SpyObj<PayrollExportService>;

  const preview = (over: Partial<PayrollPreview> = {}): PayrollPreview => ({
    fileName: 'loqzen-payroll-Acme-2026-12-21_2027-01-03-by-day.csv', rows: [{}], people: 4, regularHours: 310.5, overtimeHours: 6.25, timeOffHours: 16,
    leftOut: [], avoidedDays: 0, avoidedHours: 0, timeOffNotIncluded: [], withoutEmployeeNumber: [], hoursWithoutCostCode: 0,
    autoBreakShifts: 0, autoBreakHours: 0, fingerprint: 'F1', partial: false, timeOffHidden: false, overtimeMayChange: false, approvedWithoutHours: 0, workedOnTimeOff: 0, samplePeopleLeftOut: 0, periodNotOver: false,
    paidTimeOffTypes: ['Vacation', 'PTO'],
    ...over,
  });

  const periods = { current: { start: '2027-01-04', end: '2027-01-17' }, previous: { start: '2026-12-21', end: '2027-01-03' }, weeklyLimitHours: 40, dailyLimitHours: 0 };

  async function setup(answer = of(preview()), choice: Partial<PayrollChoice> = {}) {
    service = jasmine.createSpyObj<PayrollExportService>('PayrollExportService', ['preview', 'file']);
    service.preview.and.returnValue(answer);
    service.file.and.returnValue(of(new Blob(['x'])));
    await TestBed.configureTestingModule({ imports: [PayrollExportComponent], providers: [provideRouter([]), { provide: PayrollExportService, useValue: service }] }).compileComponents();
    fixture = TestBed.createComponent(PayrollExportComponent);
    fixture.componentRef.setInput('companyId', 'c1');
    fixture.componentRef.setInput('periods', periods);
    fixture.componentRef.setInput('sites', [{ locationId: 3, name: 'Broome St' }]);
    fixture.componentRef.setInput('choice', { period: 'previous', from: '2027-01-05', to: '2027-01-05', shape: 'day', locationId: null, ...choice });
    fixture.detectChanges();
  }

  const el = () => fixture.nativeElement as HTMLElement;
  const text = () => el().textContent!.replace(/\s+/g, ' ');
  const click = (selector: string) => { el().querySelector<HTMLElement>(selector)!.click(); fixture.detectChanges(); };
  const asked = () => service.preview.calls.mostRecent().args[1];

  it('shows who and how many hours go, before anything is downloaded', async () => {
    await setup();

    expect(asked()).toEqual({ from: '2026-12-21', to: '2027-01-03', shape: 'day', locationId: null });
    expect(el().querySelector('[data-people]')!.textContent).toContain('4');
    expect(text()).toContain('310.50');
    expect(text()).toContain('6.25');
    expect(service.file).not.toHaveBeenCalled();
  });

  it('asks again when the period or the shape changes', async () => {
    await setup();

    click('input[value="current"]');
    expect(asked().from).toBe('2027-01-04');
    click('input[value="totals"]');
    expect(asked().shape).toBe('totals');
    click('input[value="custom"]');
    expect([asked().from, asked().to]).toEqual(['2027-01-05', '2027-01-05']);
  });

  it('does not ask for dates that are backwards or too far apart', async () => {
    await setup(of(preview()), { period: 'custom', from: '2027-01-05', to: '2027-01-04' });

    expect(service.preview).not.toHaveBeenCalled();
    expect(el().querySelector('[role=alert]')!.textContent).toContain('93 days');
    expect(el().querySelector<HTMLButtonElement>('[data-download]')!.disabled).toBeTrue();
  });

  it('lists what is left out and why, as warnings that do not stop the download', async () => {
    await setup(of(preview({
      leftOut: [
        { personId: 5, personName: 'Ana', day: '2026-12-22', reason: 'waiting' },
        { personId: 6, personName: 'Bo', day: '2026-12-23', reason: 'missing-clock-out' },
      ],
      avoidedDays: 1, avoidedHours: 8, hoursWithoutCostCode: 12.5, withoutEmployeeNumber: [{ personId: 6, personName: 'Bo' }],
      timeOffNotIncluded: [{ personId: 5, personName: 'Ana', from: '2026-12-28', to: '2026-12-28', type: 'Sick', reason: 'not-paid-setting' }],
      overtimeMayChange: true, periodNotOver: true,
    })));

    expect(text()).toContain('Days left out: 2');
    expect(text()).toContain('Waiting for approval');
    expect(text()).toContain('No clock-out');
    expect(text()).toContain('marked not to be paid');
    expect(text()).toContain('Without employee number: 1');
    expect(text()).toContain('Hours without cost code: 12.50');
    expect(text()).toContain("not paid by your company's settings");
    expect(text()).toContain('Overtime may change');
    expect(text()).toContain('period has not ended');
    expect(el().querySelector<HTMLButtonElement>('[data-download]')!.disabled).toBeFalse();
  });

  it('says which absences have no approved request, and where to make one', async () => {
    await setup(of(preview({ timeOffNotIncluded: [
      { personId: 5, personName: 'Ana', from: '2026-12-22', to: '2026-12-22', type: 'Sick', reason: 'sick-no-request' },
      { personId: 6, personName: 'Bo', from: '2026-12-23', to: '2026-12-23', type: 'TimeOff', reason: 'off-no-request' },
    ] })));

    expect(text()).toContain('reported sick, no approved request');
    expect(text()).toContain('Bo, Time off');
    expect(text()).toContain('reported off, no approved request');
    expect(Array.from(el().querySelectorAll('a[data-request]')).map(a => a.getAttribute('href')))
      .toEqual(['/dashboard/schedule-grid', '/dashboard/time-off-approvals']);
  });

  it('takes you to a day left out, to fix it or to approve it', async () => {
    await setup(of(preview({ leftOut: [
      { personId: 5, personName: 'Ana', day: '2026-12-22', reason: 'waiting' },
      { personId: 6, personName: 'Bo', day: '2026-12-23', reason: 'missing-clock-out' },
    ] })));
    const opened: unknown[] = [];
    fixture.componentInstance.openDay.subscribe(d => opened.push(d));

    el().querySelectorAll<HTMLButtonElement>('[data-open-day]').forEach(b => b.click());

    expect(opened).toEqual([{ personId: 5, day: '2026-12-22', punches: false }, { personId: 6, day: '2026-12-23', punches: true }]);
  });

  it('downloads the file with the name the server gave it', async () => {
    await setup();
    spyOn(URL, 'createObjectURL').and.returnValue('blob:x');
    let name = '';
    spyOn(HTMLAnchorElement.prototype, 'click').and.callFake(function (this: HTMLAnchorElement) { name = this.download; });

    click('[data-download]');

    expect(service.file.calls.mostRecent().args).toEqual(['c1', asked(), 'F1']);
    expect(name).toBe('loqzen-payroll-Acme-2026-12-21_2027-01-03-by-day.csv');
  });

  it('has nothing to download when there are no approved hours', async () => {
    await setup(of(preview({ rows: [], people: 0 })));

    expect(text()).toContain('No approved hours');
    expect(el().querySelector<HTMLButtonElement>('[data-download]')!.disabled).toBeTrue();
  });

  it('says how many shifts lost the automatic break, and why an approved day has nothing', async () => {
    await setup(of(preview({
      autoBreakShifts: 12, autoBreakHours: 6,
      leftOut: [
        { personId: 5, personName: 'Ana', day: '2026-12-22', reason: 'break-took-all' },
        { personId: 6, personName: 'Bo', day: '2026-12-23', reason: 'no-hours' },
      ],
    })));

    expect(text()).toContain('Automatic break taken off: 12 shifts, 6.00 h in all.');
    expect(text()).toContain('The automatic break took all of it');
    expect(text()).toContain('No hours');
  });

  it('loads again and says so when the hours changed before the download', async () => {
    await setup();
    service.file.and.returnValue(throwError(() => ({ status: 409 })));
    service.preview.and.returnValue(of(preview({ people: 5, fingerprint: 'F2' })));

    click('[data-download]');

    expect(service.preview).toHaveBeenCalledTimes(2);
    expect(el().querySelector('[data-people]')!.textContent).toContain('5');
    expect(el().querySelector('[role=alert]')!.textContent).toContain('changed since you saw them');
  });

  it('says which time off types are paid, with a way to the setting', async () => {
    await setup(of(preview({ paidTimeOffTypes: ['Vacation', 'Sick'] })));

    expect(text()).toContain('Time off paid by your company\'s settings: Vacation, Sick.');
    expect(el().querySelector('[data-paid-types] a')!.getAttribute('href')).toBe('/dashboard/company-settings?tab=hours');
  });

  it('says when the preview could not be loaded', async () => {
    await setup(throwError(() => ({ status: 500 })));

    expect(el().querySelector('[role=alert]')).not.toBeNull();
    expect(el().querySelector<HTMLButtonElement>('[data-download]')!.disabled).toBeTrue();
  });
});
