import { ComponentFixture, TestBed } from '@angular/core/testing';
import { NO_ERRORS_SCHEMA } from '@angular/core';
import { of } from 'rxjs';
import { provideMockStore } from '@ngrx/store/testing';

import { ShiftsummariesComponent } from './shiftsummaries.component';
import { SummaryShift, SummaryShiftService } from 'src/app/core/services/summary-shift.service';
import { LocationService } from 'src/app/core/services/location.service';
import { PeopleService } from 'src/app/core/services/people.service';
import { AuthService } from 'src/app/core/services/auth.service';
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
    const authServiceStub = { user$: of({ personId: 1 }) };

    await TestBed.configureTestingModule({
      imports: [ShiftsummariesComponent],
      providers: [
        { provide: SummaryShiftService, useValue: summaryShiftServiceStub },
        { provide: LocationService, useValue: locationServiceStub },
        { provide: PeopleService, useValue: peopleServiceStub },
        { provide: AuthService, useValue: authServiceStub },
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

  it('skips unfinished days in a bulk approval', () => {
    const upsert = spyOn(TestBed.inject(SummaryShiftService), 'upsertApproval').and.callThrough();
    show([row({ issue: 'open' }), row({ personId: 6 })]);
    component.toggleSelectAll(true);
    component.applyBulk();

    expect(upsert.calls.count()).toBe(1);
    expect(upsert.calls.first().args[1].personId).toBe(6);
  });

  it('shows the calendar day and says when a time was not recorded', () => {
    show([row({ issue: 'missing-clock-out', maxEndTime: null })]);
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('January 5, 2027');
    expect(text).toContain('Not recorded');
    expect(text).toContain('No clock-out');
  });
});
