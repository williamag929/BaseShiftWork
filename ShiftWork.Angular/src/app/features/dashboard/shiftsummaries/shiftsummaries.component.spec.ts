import { ComponentFixture, TestBed } from '@angular/core/testing';
import { NO_ERRORS_SCHEMA } from '@angular/core';
import { NEVER, of, throwError } from 'rxjs';
import { KioskDeviceService } from 'src/app/core/services/kiosk-device.service';
import { ToastrService } from 'ngx-toastr';
import { PermissionService } from 'src/app/core/services/permission.service';
import { TimesheetDayService } from 'src/app/core/services/timesheet-day.service';
import { provideMockStore } from '@ngrx/store/testing';

import { ShiftsummariesComponent } from './shiftsummaries.component';
import { SummaryShift, SummaryShiftService } from 'src/app/core/services/summary-shift.service';
import { LocationService } from 'src/app/core/services/location.service';
import { PeopleService } from 'src/app/core/services/people.service';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';

describe('ShiftsummariesComponent', () => {
  let component: ShiftsummariesComponent;
  let fixture: ComponentFixture<ShiftsummariesComponent>;

  beforeEach(async () => {
    const summaryShiftServiceStub = {
      getSummaryShifts: () => of([]),
      upsertApproval: () => of({}),
      getPayPeriods: () => of({ current: { start: '2027-01-04', end: '2027-01-17' }, previous: { start: '2026-12-21', end: '2027-01-03' }, weeklyLimitHours: 48, dailyLimitHours: 0 })
    };
    const locationServiceStub = { getLocations: () => of([]) };
    const peopleServiceStub = { getPeople: () => of([]) };

    await TestBed.configureTestingModule({
      imports: [ShiftsummariesComponent],
      providers: [
        { provide: SummaryShiftService, useValue: summaryShiftServiceStub },
        { provide: LocationService, useValue: locationServiceStub },
        { provide: PeopleService, useValue: peopleServiceStub },
        { provide: PermissionService, useValue: { hasPermission: () => true } },
        { provide: TimesheetDayService, useValue: { get: () => NEVER } },
        { provide: KioskDeviceService, useValue: { refusedPunches: () => of({ items: [], total: 0 }) } },
        { provide: ToastrService, useValue: {} },
        provideMockStore({ initialState: {}, selectors: [{ selector: selectActiveCompany, value: { companyId: 'test' } }] })
      ],
      schemas: [NO_ERRORS_SCHEMA]
    })
    .compileComponents();

    fixture = TestBed.createComponent(ShiftsummariesComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('should create', () => {
    expect(component).toBeTruthy();
  });

  const row = (over: Partial<SummaryShift>): SummaryShift => ({
    day: '2027-01-05T00:00:00Z', personId: 5, personName: 'Ana', locationId: 1, locationName: 'A', areaId: 0, areaName: '',
    minStartTime: '2027-01-05T12:00:00Z', maxEndTime: '2027-01-05T20:00:00Z', breakTime: 30, totalHours: 7.5, regularHours: 7.5, overtimeHours: 0, status: 'shifted', issue: null, ...over
  });

  function show(rows: SummaryShift[]) {
    component.shiftsList = rows;
    component.shifts$ = of(rows);
    fixture.detectChanges();
  }

  const week = () => [
    row({ status: 'approved' }), row({ day: '2027-01-06T00:00:00Z', regularHours: 2, overtimeHours: 5.5 }),
    row({ day: '2027-01-06T00:00:00Z', locationId: 2, regularHours: 0, overtimeHours: 1, totalHours: 1 }),
    row({ day: '2027-01-07T00:00:00Z', status: 'avoid' }), row({ personId: 6, personName: '=Zoe', status: 'approved' })
  ];

  function saved(run: () => void): Promise<string> {
    const blob = spyOn(URL, 'createObjectURL').and.returnValue('blob:x');
    spyOn(HTMLAnchorElement.prototype, 'click');
    run();
    return (blob.calls.mostRecent().args[0] as Blob).text();
  }

  it('adds up regular and overtime hours by person, without the days not paid', () => {
    show(week());
    const cells = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('.totals tbody tr')).map(r => Array.from(r.querySelectorAll('td')).map(c => c.textContent));
    expect(cells).toEqual([['=Zoe', '7.50', '0.00', '7.50', '0'], ['Ana', '9.50', '6.50', '16.00', '1']]);
  });

  it('exports the same totals, and says which days are missing', async () => {
    show(week());
    component.exportApprovedOnly = false;
    const all = await saved(() => component.exportTotals());
    expect(all).toContain('Ana,');
    expect(all).toMatch(/Ana,.*,9\.5,6\.5,16,1/);
    expect(all).toContain("'=Zoe");
  });

  it('exports only approved hours when asked, and still counts the days left out', async () => {
    show(week());
    expect(await saved(() => component.exportTotals())).toMatch(/Ana,.*,7\.5,0,7\.5,1/);
  });

  it('puts the days the hours belong to in the file, not the ones being typed', async () => {
    spyOn(TestBed.inject(SummaryShiftService), 'getSummaryShifts').and.returnValue(of(week()));
    component.usePeriod({ start: '2027-01-04', end: '2027-01-17' });
    fixture.detectChanges();
    component.filterForm.patchValue({ startDate: '2027-02-01', endDate: '2027-02-14' });
    expect(await saved(() => component.exportTotals())).toContain('Ana,2027-01-04,2027-01-17,');
  });

  it('exports rounded hours that still add up', async () => {
    show([row({ status: 'approved', regularHours: 1 / 6, overtimeHours: 1 / 6, totalHours: 1 / 3 })]);
    expect(await saved(() => component.exportTotals())).toMatch(/,0\.16,0\.17,0\.33,0/);
  });

  it('splits the hours of each row in the detailed export', async () => {
    show(week());
    component.exportApprovedOnly = false;
    const csv = await saved(() => component.exportToCsv());
    expect(csv).toContain('Regular Hours,Overtime Hours,Total Hours');
    expect(csv).toContain(',30,2,5.5,7.5,,,');
  });

  it('says in the detailed export which hours were not simply clocked', async () => {
    show([row({ status: 'approved', breakAutoDeducted: true, corrected: true, issue: 'auto-clock-out' })]);
    expect(await saved(() => component.exportToCsv())).toContain(',7.5,yes,yes,auto-clock-out');
  });

  it('says from how many hours overtime starts', () => {
    show([row({})]);
    expect((fixture.nativeElement as HTMLElement).querySelector('.rule')?.textContent).toContain('Overtime after 48 h a week.');
  });

  it('opens the day of a row to correct it, and loads the hours again only when something was saved', () => {
    show([row({})]);
    const get = spyOn(TestBed.inject(SummaryShiftService), 'getSummaryShifts').and.returnValue(of([]));
    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('.correct-btn')!.click();
    expect(component.correcting).toEqual({ personId: 5, day: '2027-01-05' });
    component.corrected(false);
    expect(get).not.toHaveBeenCalled();
    component.corrected(true);
    expect(get).toHaveBeenCalledTimes(1);
  });

  it('asks for a whole pay period', () => {
    const get = spyOn(TestBed.inject(SummaryShiftService), 'getSummaryShifts').and.returnValue(of([]));
    const button = (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('.period-btn')[0];
    button.click();
    fixture.detectChanges();
    expect(get.calls.mostRecent().args.slice(1, 3)).toEqual(['2026-12-21', '2027-01-03']);
    expect(button.classList).toContain('active');
  });

  it('asks for the hours again, once, when days stop being paid', () => {
    show(week());
    const get = spyOn(TestBed.inject(SummaryShiftService), 'getSummaryShifts').and.returnValue(of([]));
    component.onStatusChange(component.shiftsList[4], 'shifted');
    expect(get).not.toHaveBeenCalled();
    component.onStatusChange(component.shiftsList[0], 'avoid');
    expect(get).toHaveBeenCalledTimes(1);
  });

  it('blocks approval of the whole day when one site is unfinished', () => {
    const done = row({}), unfinished = row({ locationId: 2, issue: 'missing-clock-out', maxEndTime: null });
    show([done, unfinished, row({ personId: 6 })]);

    expect(component.canApprove(done)).toBeFalse();
    expect(component.canApprove(component.shiftsList[2])).toBeTrue();
  });

  it('says who approves a day worked at two sites instead of offering it', () => {
    show([row({ needsBothSites: true })]);

    expect(component.canApprove(component.shiftsList[0])).toBeFalse();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Worked at two sites: somebody who sees both approves it');
    expect(el.querySelector('.correct-btn')).toBeNull();
    expect(el.querySelector('.summary-table tbody select')).toBeNull();
  });

  it('lets an automatic clock-out be approved', () => {
    show([row({ issue: 'auto-clock-out' })]);
    expect(component.canApprove(component.shiftsList[0])).toBeTrue();
  });

  it('leaves automatic clock-outs out of a bulk approval', () => {
    const upsert = spyOn(TestBed.inject(SummaryShiftService), 'upsertApproval').and.callThrough();
    show([row({ issue: 'auto-clock-out' }), row({ personId: 6 })]);
    component.toggleSelectAll(true);
    component.applyBulk();
    expect(upsert.calls.allArgs().map(a => a[1].personId)).toEqual([6]);
  });

  it('marks days approved before hours were kept', () => {
    show([row({ status: 'approved', approvedWithoutHours: true })]);
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Approved before hours were kept');
  });

  it('skips unfinished days in a bulk approval', () => {
    const upsert = spyOn(TestBed.inject(SummaryShiftService), 'upsertApproval').and.callThrough();
    show([row({ issue: 'open' }), row({ personId: 6 })]);
    component.toggleSelectAll(true);
    component.applyBulk();

    expect(upsert.calls.count()).toBe(1);
    expect(upsert.calls.first().args[1].personId).toBe(6);
  });

  const text = () => (fixture.nativeElement as HTMLElement).textContent;

  it('leaves your own days out of a bulk approval when somebody else can, and counts them', () => {
    const upsert = spyOn(TestBed.inject(SummaryShiftService), 'upsertApproval').and.callThrough();
    show([row({ ownApproval: 'another' }), row({ ownApproval: 'another', locationId: 2 }), row({ personId: 6 })]);
    component.toggleSelectAll(true);
    component.applyBulk();
    fixture.detectChanges();

    expect(upsert.calls.allArgs().map(a => a[1].personId)).toEqual([6]);
    expect(component.canApprove(component.shiftsList[0])).toBeFalse();
    expect(text()).toContain('Your own days left out: 1');
    expect(text()).toContain('Yours: someone else approves it');
  });

  it('counts only your own days that still needed approval, until the next action', () => {
    show([row({ ownApproval: 'another', status: 'approved' }), row({ ownApproval: 'another', day: '2027-01-06T00:00:00Z' }), row({ personId: 6 })]);
    component.toggleSelectAll(true);
    component.applyBulk();
    expect(component.ownLeftOut).toBe(1);

    component.onStatusChange(component.shiftsList[2], 'shifted');
    expect(component.ownLeftOut).toBe(0);

    component.applyBulk();
    component.getShifts();
    expect(component.ownLeftOut).toBe(0);
  });

  it('keeps the count when the bulk approval itself reloads the hours', () => {
    show([row({ ownApproval: 'another' }), row({ personId: 6, status: 'avoid' })]);
    component.toggleSelectAll(true);
    component.applyBulk();
    expect(component.ownLeftOut).toBe(1);
  });

  it('says when your own day is approved by you, before and after', () => {
    show([row({ ownApproval: 'self' })]);
    expect(component.canApprove(component.shiftsList[0])).toBeTrue();
    expect(text()).toContain('Yours: nobody else can approve it');
    show([row({ status: 'approved', approvedByThemselves: true })]);
    expect(text()).toContain('Approved by the same person');
  });

  it('says why the server refused your own day', () => {
    spyOn(TestBed.inject(SummaryShiftService), 'upsertApproval').and.returnValue(throwError(() => ({ status: 403, error: { code: 'own_hours' } })));
    show([row({})]);
    component.onStatusChange(component.shiftsList[0], 'approved');
    fixture.detectChanges();
    expect(text()).toContain('Someone else has to approve your own hours');
  });

  it('sends the calendar day as it is and updates every site of that day', () => {
    const upsert = spyOn(TestBed.inject(SummaryShiftService), 'upsertApproval').and.callThrough();
    show([row({ changedAfterApproval: true }), row({ locationId: 2 })]);
    component.onStatusChange(component.shiftsList[0], 'approved');

    expect(upsert.calls.first().args[1].day).toBe('2027-01-05');
    expect(component.shiftsList.map(s => s.status)).toEqual(['approved', 'approved']);
    expect(component.shiftsList[0].changedAfterApproval).toBeFalse();
  });

  it('says why when the server refuses an approval', () => {
    spyOn(TestBed.inject(SummaryShiftService), 'upsertApproval').and.returnValue(throwError(() => ({ status: 409 })));
    show([row({})]);
    component.onStatusChange(component.shiftsList[0], 'approved');
    fixture.detectChanges();

    expect((fixture.nativeElement as HTMLElement).querySelector('[role=alert]')?.textContent).toContain('Finish the clock-in');
    expect(component.shiftsList[0].status).toBe('shifted');
  });

  it('shows the calendar day and says when a time was not recorded', () => {
    show([row({ issue: 'missing-clock-out', maxEndTime: null })]);
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('January 5, 2027');
    expect(text).toContain('Not recorded');
    expect(text).toContain('No clock-out');
  });
});
