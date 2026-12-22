import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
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
    api = jasmine.createSpyObj('ShiftEventService', ['getShiftEventsByPersonId', 'createShiftEvent', 'updateShiftEvent', 'deleteShiftEvent']);
    api.getShiftEventsByPersonId.and.callFake(() => of(events));
    api.createShiftEvent.and.callFake((_: string, e: any) => of(e));
    api.updateShiftEvent.and.callFake((_: string, __: string, e: any) => of(e));
    api.deleteShiftEvent.and.returnValue(of(undefined));
    await TestBed.configureTestingModule({
      imports: [ShiftHistoryModalComponent],
      providers: [
        { provide: ShiftEventService, useValue: api },
        { provide: ScheduleService, useValue: { getSchedules: () => of(schedules) } },
        { provide: LocationService, useValue: { getLocations: () => of([{ locationId: 1, timezone: 'America/Los_Angeles' }]) } }
      ]
    }).compileComponents();
    fixture = TestBed.createComponent(ShiftHistoryModalComponent);
    component = fixture.componentInstance;
    component.personId = 5;
    component.companyId = '77';
  });

  it('keeps a night shift on the day it started', async () => {
    events = [punch('clockin', local(0, 22)), punch('clockout', local(1, 6))];
    await open();
    expect(component.historyEntries.length).toBe(1);
    expect(component.historyEntries[0].duration).toBe('8h 0m');
  });

  it('saves an earlier clock-out on the next day', async () => {
    events = [punch('clockin', local(0, 22))];
    await open();
    component.startEditClockTimes(component.historyEntries[0]);
    component.editClockOutTime = '06:00';
    await component.saveClockTimes(component.historyEntries[0]);

    expect(api.updateShiftEvent).not.toHaveBeenCalled();
    expect(api.createShiftEvent.calls.first().args[1].eventType).toBe('clockout');
    expect(api.createShiftEvent.calls.first().args[1].eventDate).toEqual(local(1, 6));
  });

  it('adds a missing clock-in', async () => {
    events = [punch('clockout', local(0, 15, 30))];
    await open();
    expect(component.historyEntries[0].status).toBe('partial');
    component.startEditClockTimes(component.historyEntries[0]);
    component.editClockInTime = '07:00';
    await component.saveClockTimes(component.historyEntries[0]);

    expect(api.createShiftEvent.calls.count()).toBe(1);
    expect(api.createShiftEvent.calls.first().args[1].eventType).toBe('clockin');
    expect(api.createShiftEvent.calls.first().args[1].eventDate).toEqual(local(0, 7));
  });

  it('correcting an automatic clock-out removes the mark and keeps the site', async () => {
    events = [punch('clockin', local(0, 7)), punch('clockout', local(0, 19), { eventObject: '{"autoClockOut":true,"LocationId":1}' })];
    await open();
    component.startEditClockTimes(component.historyEntries[0]);
    component.editClockOutTime = '15:30';
    await component.saveClockTimes(component.historyEntries[0]);

    expect(api.updateShiftEvent.calls.count()).toBe(1);
    expect(JSON.parse(api.updateShiftEvent.calls.first().args[2].eventObject as any)).toEqual({ manualClockOut: true, locationId: 1 });
  });

  it('does not touch the first shift when the second one is open', async () => {
    events = [punch('clockin', local(0, 7)), punch('clockout', local(0, 11)), punch('clockin', local(0, 13))];
    await open();
    component.startEditClockTimes(component.historyEntries[0]);
    component.editClockOutTime = '17:00';
    await component.saveClockTimes(component.historyEntries[0]);
    expect(api.updateShiftEvent).not.toHaveBeenCalled();
    expect(api.createShiftEvent.calls.count()).toBe(1);
  });

  it('deletes a punch after asking', async () => {
    events = [punch('clockin', local(0, 7)), punch('clockin', local(0, 7, 5))];
    await open();
    const confirm = spyOn(window, 'confirm').and.returnValue(false);
    await component.deletePunch(component.punches(component.historyEntries[0])[1]);
    expect(api.deleteShiftEvent).not.toHaveBeenCalled();
    confirm.and.returnValue(true);
    await component.deletePunch(component.punches(component.historyEntries[0])[1]);
    expect(api.deleteShiftEvent).toHaveBeenCalledOnceWith('77', events[1].eventLogId);
  });

  it('approves a missed shift at the hours of the site', async () => {
    const d = local(0, 0);
    const wall = (h: number) => new Date(Date.UTC(d.getFullYear(), d.getMonth(), d.getDate(), h));
    schedules = [{ scheduleId: 1, personId: 5, locationId: 1, startDate: wall(7), endDate: wall(15), status: 'published' }];
    await open();
    expect(component.historyEntries[0].status).toBe('missed');
    await component.approveMissedShift(component.historyEntries[0]);

    const hours = api.createShiftEvent.calls.allArgs().map(a => new Date(a[1].eventDate).toLocaleTimeString('en-US', { timeZone: 'America/Los_Angeles', hour: 'numeric' }));
    expect(hours).toEqual(['7 AM', '3 PM']);
  });

  it('does not call a worked day missed', async () => {
    const d = local(0, 0);
    schedules = [{ scheduleId: 1, personId: 5, locationId: 1, startDate: new Date(Date.UTC(d.getFullYear(), d.getMonth(), d.getDate(), 7)), endDate: new Date(Date.UTC(d.getFullYear(), d.getMonth(), d.getDate(), 15)), status: 'published' }];
    events = [punch('clockin', local(0, 7)), punch('clockout', local(0, 15))];
    await open();
    expect(component.historyEntries.map(e => e.status)).toEqual(['completed']);
  });
});
