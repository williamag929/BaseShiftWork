import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { NEVER, of } from 'rxjs';
import { DayCorrectionComponent } from '../shiftsummaries/day-correction.component';
import { TimesheetDayService } from 'src/app/core/services/timesheet-day.service';
import { SummaryShiftService } from 'src/app/core/services/summary-shift.service';
import { PeopleService } from 'src/app/core/services/people.service';
import { PermissionService } from 'src/app/core/services/permission.service';
import { ShiftHistoryModalComponent } from './shift-history-modal.component';
import { ShiftEventService } from 'src/app/core/services/shift-event.service';
import { ScheduleService } from 'src/app/core/services/schedule.service';
import { LocationService } from 'src/app/core/services/location.service';

describe('ShiftHistoryModalComponent', () => {
  let fixture: ComponentFixture<ShiftHistoryModalComponent>;
  let component: ShiftHistoryModalComponent;
  let events: any[];
  let schedules: any[];
  let api: jasmine.SpyObj<ShiftEventService>;

  // A day last week, in the browser's own time zone.
  const base = new Date();
  const local = (dayOffset: number, h: number, m = 0) => new Date(base.getFullYear(), base.getMonth(), base.getDate() - 5 + dayOffset, h, m);
  const punch = (eventType: string, eventDate: Date, over: object = {}) => ({ eventLogId: `${eventType}-${eventDate.getTime()}`, eventType, eventDate, personId: 5, ...over });

  async function open() {
    component.loadHistory();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  beforeEach(async () => {
    events = [];
    schedules = [];
    api = jasmine.createSpyObj('ShiftEventService', ['getShiftEventsByPersonId', 'createShiftEvent']);
    api.getShiftEventsByPersonId.and.callFake(() => of(events));
    api.createShiftEvent.and.callFake((_: string, e: any) => of(e));
    await TestBed.configureTestingModule({
      imports: [ShiftHistoryModalComponent],
      providers: [
        { provide: ShiftEventService, useValue: api },
        { provide: TimesheetDayService, useValue: { get: () => NEVER } },
        { provide: SummaryShiftService, useValue: {} },
        { provide: PeopleService, useValue: {} },
        { provide: PermissionService, useValue: { hasPermission: () => true } },
        { provide: ScheduleService, useValue: { getSchedules: () => of(schedules) } },
        { provide: LocationService, useValue: { getLocations: () => of([{ locationId: 1, timezone: 'America/Los_Angeles' }]) } }
      ]
    }).compileComponents();
    fixture = TestBed.createComponent(ShiftHistoryModalComponent);
    component = fixture.componentInstance;
    component.personId = 5;
    component.companyId = '77';
  });

  it('writes a punch on a 12-hour clock', () => {
    expect(component.formatTime(local(0, 15, 30))).toMatch(/^3:30\sPM$/);
    expect(component.formatTime(undefined)).toBe('--:--');
  });

  it('keeps a night shift on the day it started', async () => {
    events = [punch('clockin', local(0, 22)), punch('clockout', local(1, 6))];
    await open();
    expect(component.historyEntries.length).toBe(1);
    expect(component.historyEntries[0].duration).toBe('8h 0m');
  });

  it('corrects the day in the same form as timesheets, and reloads what was saved', async () => {
    events = [punch('clockin', local(0, 7))];
    await open();
    component.correct(component.historyEntries[0]);
    fixture.detectChanges();
    const form = fixture.debugElement.query(By.directive(DayCorrectionComponent)).componentInstance as DayCorrectionComponent;
    expect([form.companyId, form.personId, form.day]).toEqual(['77', 5, local(0, 0).toLocaleDateString('en-CA')]);
    api.getShiftEventsByPersonId.calls.reset();
    form.closed.emit(true);
    expect(component.correctingDay).toBeNull();
    expect(api.getShiftEventsByPersonId).toHaveBeenCalledTimes(1);
  });

  it('offers the planned hours of a missed shift, to be saved with a reason', async () => {
    const d = local(0, 0);
    const wall = (h: number) => new Date(Date.UTC(d.getFullYear(), d.getMonth(), d.getDate(), h));
    schedules = [{ scheduleId: 1, personId: 5, locationId: 1, startDate: wall(7), endDate: wall(15), status: 'published' }];
    await open();
    expect(component.historyEntries[0].status).toBe('missed');
    component.correct(component.historyEntries[0]);
    expect(component.planned).toEqual({ start: '07:00', end: '15:00', locationId: 1 });
    expect(api.createShiftEvent).not.toHaveBeenCalled();
  });

  it('does not call a worked day missed', async () => {
    const d = local(0, 0);
    schedules = [{ scheduleId: 1, personId: 5, locationId: 1, startDate: new Date(Date.UTC(d.getFullYear(), d.getMonth(), d.getDate(), 7)), endDate: new Date(Date.UTC(d.getFullYear(), d.getMonth(), d.getDate(), 15)), status: 'published' }];
    events = [punch('clockin', local(0, 7)), punch('clockout', local(0, 15))];
    await open();
    expect(component.historyEntries.map(e => e.status)).toEqual(['completed']);
  });
});
