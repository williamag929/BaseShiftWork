import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { CommonModule } from '@angular/common';
import { RouterModule, provideRouter } from '@angular/router';
import { provideMockStore } from '@ngrx/store/testing';
import { BehaviorSubject, of, throwError } from 'rxjs';
import { DashboardOverviewComponent } from './overview.component';
import { ActiveSiteService } from 'src/app/core/services/active-site.service';
import { PermissionService } from 'src/app/core/services/permission.service';
import { SummaryShiftService } from 'src/app/core/services/summary-shift.service';
import { ReplacementRequestService } from 'src/app/core/services/replacement-request.service';
import { TimeOffRequestService } from 'src/app/core/services/time-off-request.service';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';

describe('DashboardOverviewComponent', () => {
  let fixture: ComponentFixture<DashboardOverviewComponent>;
  let sites: jasmine.SpyObj<ActiveSiteService>;
  let summaries: jasmine.SpyObj<SummaryShiftService>;
  let timeOff: jasmine.SpyObj<TimeOffRequestService>;
  let can: jasmine.Spy;
  let offers: jasmine.SpyObj<ReplacementRequestService>;
  const yes = (more: object = {}) => ({ shiftId: 2, requestId: 9, personId: 12, name: 'Cal Diaz', start: '2027-03-08T07:00:00Z', end: '2027-03-08T15:00:00Z', isRest: false,
    locationName: '145 Broome St', holderName: 'Ben Ode', version: 'v1', why: [{ code: 'weekly_max', blocking: false, hours: 45.5, limit: 40 }], ...more });
  const give = () => Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('button')).find(b => b.textContent!.includes('Give it to Cal Diaz'));
  const text = () => (fixture.nativeElement as HTMLElement).textContent!.replace(/\s+/g, ' ');
  const rows = () => Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('[aria-labelledby="overview-waiting"] li')).map(r => r.textContent!.trim());
  const row = (personId: number, day: string, status = 'shifted') => ({ personId, day, status }) as any;

  beforeEach(() => {
    sites = jasmine.createSpyObj('ActiveSiteService', ['getAttendanceNow', 'getActiveSiteStatus']);
    sites.getAttendanceNow.and.returnValue(of({ notArrived: [], notOut: [], remindersOn: true }));
    sites.getActiveSiteStatus.and.returnValue(of([]));
    summaries = jasmine.createSpyObj('SummaryShiftService', ['getPayPeriods', 'getSummaryShifts', 'getOvertimeOutlook']);
    summaries.getPayPeriods.and.returnValue(of({ previous: { start: '2026-12-06', end: '2026-12-19' } } as any));
    summaries.getSummaryShifts.and.returnValue(of([]));
    summaries.getOvertimeOutlook.and.returnValue(of({ weekStart: '', weekEnd: '', weeklyLimitHours: 40, dailyLimitHours: 0, people: [] }));
    timeOff = jasmine.createSpyObj('TimeOffRequestService', ['getTimeOffRequests']);
    timeOff.getTimeOffRequests.and.returnValue(of([]));
    can = jasmine.createSpy().and.returnValue(true);
    offers = jasmine.createSpyObj('ReplacementRequestService', ['getWaitingOffers', 'accept']);
    offers.getWaitingOffers.and.returnValue(of([]));
    offers.accept.and.returnValue(of({} as any));
    TestBed.configureTestingModule({
      declarations: [DashboardOverviewComponent],
      imports: [CommonModule, RouterModule],
      providers: [
        provideRouter([]),
        provideMockStore({ selectors: [{ selector: selectActiveCompany, value: { companyId: 'c1' } }] }),
        { provide: ActiveSiteService, useValue: sites },
        { provide: SummaryShiftService, useValue: summaries },
        { provide: TimeOffRequestService, useValue: timeOff },
        { provide: ReplacementRequestService, useValue: offers },
        { provide: PermissionService, useValue: { hasPermission: can, permissions$: new BehaviorSubject({}) } },
      ],
    });
    fixture = TestBed.createComponent(DashboardOverviewComponent);
  });

  it('lists only what is waiting, and counts a person and day once', () => {
    summaries.getSummaryShifts.and.returnValue(of([row(5, 'd1'), row(5, 'd1'), row(5, 'd2'), row(6, 'd1', 'approved'), row(6, 'd2', 'avoid')]));
    timeOff.getTimeOffRequests.and.returnValue(of([{} as any]));
    fixture.detectChanges();
    expect(rows()).toEqual(['Days of work to approve2', 'Time off requests to answer1']);
  });

  it('says when nothing is waiting', () => {
    fixture.detectChanges();
    expect(text()).toContain('Nothing is waiting for you.');
    expect(text()).toContain('nobody goes over');
  });

  it('never says nothing is waiting when part of it failed', () => {
    timeOff.getTimeOffRequests.and.returnValue(throwError(() => new Error('x')));
    fixture.detectChanges();
    expect(text()).not.toContain('Nothing is waiting');
    expect(text()).toContain("couldn't be loaded");
  });

  it('shows real hours for overtime', () => {
    summaries.getOvertimeOutlook.and.returnValue(of({ weekStart: '', weekEnd: '', weeklyLimitHours: 40, dailyLimitHours: 0,
      people: [{ personId: 5, name: 'Luis', workedHours: 34, plannedHours: 8.5, overtimeHours: 0, expectedOvertimeHours: 2.5 }] }));
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).querySelector('tbody')!.textContent).toContain('Luis34 h8.5 h0 h2.5 h');
  });

  it('asks only for what the role can see', () => {
    can.and.callFake((p: string) => p === 'timeoff-requests.read');
    fixture.detectChanges();
    expect(sites.getAttendanceNow).not.toHaveBeenCalled();
    expect(summaries.getOvertimeOutlook).not.toHaveBeenCalled();
    expect(text()).not.toContain('Working now');
  });

  it('does not count its own requests as waiting for who cannot answer them', () => {
    can.and.callFake((p: string) => p !== 'timeoff-requests.approve');
    fixture.detectChanges();
    expect(timeOff.getTimeOffRequests).not.toHaveBeenCalled();
  });

  it('tells a role without any of it where to go', () => {
    can.and.returnValue(false);
    fixture.detectChanges();
    expect(text()).toContain("Your role doesn't include this summary");
  });

  it('lists a yes that waits, with whose shift it is and why', () => {
    offers.getWaitingOffers.and.returnValue(of([yes()]));
    fixture.detectChanges();
    expect(text()).toContain('Cal Diaz said yes');
    expect(text()).toContain("Ben Ode's shift");
    expect(text()).toContain("45.5 h that week: the company's most is 40");
    expect(text()).not.toContain('Nothing is waiting');
    expect(give()).toBeDefined();
  });

  it('gives the shift as it was shown, and reads the list again', () => {
    offers.getWaitingOffers.and.returnValue(of([yes()]));
    fixture.detectChanges();
    spyOn(TestBed.inject(ConfirmService), 'ask').and.returnValue(of(true));
    offers.accept.and.callFake(() => {
      offers.getWaitingOffers.and.returnValue(of([]));
      return of({} as any);
    });
    give()!.click();
    fixture.detectChanges();
    expect(offers.accept).toHaveBeenCalledWith('c1', 9, 12, true, 'v1');
    expect(text()).toContain('Nothing is waiting for you.');
  });

  it('does not give a shift that changed since it was read', () => {
    offers.getWaitingOffers.and.returnValue(of([yes()]));
    fixture.detectChanges();
    spyOn(TestBed.inject(ConfirmService), 'ask').and.returnValue(of(true));
    offers.getWaitingOffers.and.returnValue(of([yes({ version: 'v2' })]));
    give()!.click();
    fixture.detectChanges();
    expect(offers.accept).not.toHaveBeenCalled();
    expect(text()).toContain('The shift changed. Nothing was saved');
  });

  it('never says nothing is waiting when the yeses could not be read', () => {
    offers.getWaitingOffers.and.returnValue(throwError(() => new Error('x')));
    fixture.detectChanges();
    expect(text()).not.toContain('Nothing is waiting');
    expect(text()).toContain("couldn't be loaded");
  });

  it('does not ask for yeses that this role could not confirm', () => {
    can.and.callFake((p: string) => p !== 'schedules.update' && p !== 'replacement-requests.update');
    fixture.detectChanges();
    expect(offers.getWaitingOffers).not.toHaveBeenCalled();
  });
});
