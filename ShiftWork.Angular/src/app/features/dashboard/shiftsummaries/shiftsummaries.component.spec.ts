import { ComponentFixture, TestBed } from '@angular/core/testing';
import { NO_ERRORS_SCHEMA } from '@angular/core';
import { of, throwError } from 'rxjs';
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
      upsertApproval: () => of({})
    };
    const locationServiceStub = { getLocations: () => of([]) };
    const peopleServiceStub = { getPeople: () => of([]) };

    await TestBed.configureTestingModule({
      imports: [ShiftsummariesComponent],
      providers: [
        { provide: SummaryShiftService, useValue: summaryShiftServiceStub },
        { provide: LocationService, useValue: locationServiceStub },
        { provide: PeopleService, useValue: peopleServiceStub },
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
    minStartTime: '2027-01-05T12:00:00Z', maxEndTime: '2027-01-05T20:00:00Z', breakTime: 30, totalHours: 7.5, status: 'shifted', issue: null, ...over
  });

  function show(rows: SummaryShift[]) {
    component.shiftsList = rows;
    component.shifts$ = of(rows);
    fixture.detectChanges();
  }

  it('blocks approval of the whole day when one site is unfinished', () => {
    const done = row({}), unfinished = row({ locationId: 2, issue: 'missing-clock-out', maxEndTime: null });
    show([done, unfinished, row({ personId: 6 })]);

    expect(component.canApprove(done)).toBeFalse();
    expect(component.canApprove(component.shiftsList[2])).toBeTrue();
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
