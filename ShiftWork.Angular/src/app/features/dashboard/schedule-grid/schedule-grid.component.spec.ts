import { importProvidersFrom } from '@angular/core';
import { ToastrModule, ToastrService } from 'ngx-toastr';
import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import { HttpErrorResponse } from '@angular/common/http';
import { registerLocaleData } from '@angular/common';
import localeEs from '@angular/common/locales/es';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { provideRouter } from '@angular/router';
import { provideMockStore } from '@ngrx/store/testing';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { ScheduleGridData, ShiftBlock } from 'src/app/core/models/schedule-grid.model';
import { of, throwError } from 'rxjs';
import { ScheduleGridComponent } from './schedule-grid.component';

describe('ScheduleGridComponent (Loqzen design system)', () => {
  let fixture: ComponentFixture<ScheduleGridComponent>;
  let component: ScheduleGridComponent;

  const monday = new Date(Date.UTC(2026, 10, 2));
  const day = (offset: number) => new Date(Date.UTC(2026, 10, 2 + offset));

  function shift(overrides: Partial<ShiftBlock> = {}): ShiftBlock {
    return {
      scheduleShiftId: 1,
      personId: 10,
      personName: 'Ana Ruiz',
      startTime: '7am',
      endTime: '3pm',
      startDate: new Date(Date.UTC(2026, 10, 2, 7)),
      endDate: new Date(Date.UTC(2026, 10, 2, 15)),
      areaName: 'Lobby',
      status: 'published',
      ...overrides,
    };
  }

  function grid(stats: Partial<ScheduleGridData['stats']> = {}, shifts: ShiftBlock[] = [shift()]): ScheduleGridData {
    return {
      weekStart: monday,
      weekEnd: day(6),
      locationName: 'HQ',
      teamMembers: [{ personId: 10, initials: 'AR', fullName: 'Ana Ruiz', totalHours: '8h' }],
      days: Array.from({ length: 7 }, (_, i) => ({
        date: day(i),
        dayName: `D${i}`,
        unavailableCount: 0,
        shifts: i === 0 ? shifts : [],
      })),
      stats: {
        empty: 0,
        unpublished: 0,
        published: 0,
        requireConfirmation: 0,
        openShifts: 0,
        warnings: 0,
        leaveApproved: 0,
        leavePending: 0,
        unavailable: 0,
        ...stats,
      },
    };
  }

  it('writes the time of a block on a 12-hour clock, as the page language does', async () => {
    registerLocaleData(localeEs);
    await setup(grid());
    const at = new Date(Date.UTC(2026, 10, 2, 19, 5));

    expect(component.formatTime(at)).toMatch(/^7:05\sPM$/);
    (component as unknown as { locale: string }).locale = 'es';
    expect(component.formatTime(at)).toMatch(/^7:05\sp\.\s?m\.$/);
  });

  async function setup(data: ScheduleGridData) {
    await TestBed.configureTestingModule({
      imports: [ScheduleGridComponent],
      providers: [
        provideNoopAnimations(),
        importProvidersFrom(ToastrModule.forRoot()),
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        provideMockStore({ selectors: [{ selector: selectActiveCompany, value: null }] }),
      ],
    }).compileComponents();
    fixture = TestBed.createComponent(ScheduleGridComponent);
    component = fixture.componentInstance;
    component.gridData = data;
    component.viewMode = 'single';
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  const el = () => fixture.nativeElement as HTMLElement;

  it('header has exactly one primary button and it publishes', async () => {
    await setup(grid({ unpublished: 7 }));
    const primaries = el().querySelectorAll('button[variant="primary"]');
    expect(primaries.length).toBe(1);
    const publish = primaries[0] as HTMLButtonElement;
    expect(publish.textContent?.replace(/\s+/g, ' ').trim()).toBe('Publish 7 shifts');
    expect(publish.closest('lz-page-header')).not.toBeNull();
    const spy = spyOn(component, 'onPublishAllShifts');
    publish.click();
    expect(spy).toHaveBeenCalled();
  });

  it('uses a singular label for one unpublished shift', async () => {
    await setup(grid({ unpublished: 1 }));
    const publish = el().querySelector('button[variant="primary"]') as HTMLButtonElement;
    expect(publish.textContent?.replace(/\s+/g, ' ').trim()).toBe('Publish 1 shift');
  });

  it('has no More options button and a non-interactive summary strip', async () => {
    await setup(grid({ unpublished: 3 }));
    expect(el().querySelector('[aria-label="More options"]')).toBeNull();
    expect(el().querySelectorAll('lz-summary-strip button').length).toBe(0);
  });

  it('primary button is disabled with "All shifts published" when nothing is unpublished', async () => {
    await setup(grid({ unpublished: 0 }));
    const publish = el().querySelector('button[variant="primary"]') as HTMLButtonElement;
    expect(publish.disabled).toBeTrue();
    expect(publish.textContent?.replace(/\s+/g, ' ').trim()).toBe('All shifts published');
  });

  it('summaryItems omits zero counts', async () => {
    await setup(grid({ unpublished: 3, openShifts: 0, warnings: 2, leavePending: 0, unavailable: 1 }));
    const items = component.summaryItems;
    expect(items.map(i => i.id)).toEqual(['drafts', 'warnings', 'unavailable']);
    expect(items.map(i => i.tone)).toEqual(['draft', 'danger', 'neutral']);
    expect(items[0].count).toBe(3);
    expect(el().querySelector('lz-summary-strip')).not.toBeNull();
  });

  it('summaryItems keeps the same array while counts are unchanged', async () => {
    await setup(grid({ unpublished: 3 }));
    const first = component.summaryItems;
    fixture.detectChanges();
    expect(component.summaryItems).toBe(first);
    component.gridData = grid({ unpublished: 4 });
    expect(component.summaryItems).not.toBe(first);
    expect(component.summaryItems[0].count).toBe(4);
  });

  it('horizon buttons have accessible names containing their visible text', async () => {
    await setup(grid());
    const buttons = Array.from(el().querySelectorAll('[role="group"] button')) as HTMLButtonElement[];
    expect(buttons.length).toBe(4);
    for (const b of buttons) {
      expect(b.getAttribute('aria-label')).toContain(b.textContent!.trim());
    }
    expect(buttons[0].getAttribute('aria-label')).toBe('1W, 1 week');
  });

  it('renders lz-shift-block with mapped status', async () => {
    await setup(grid({}, [shift({ status: 'unpublished' })]));
    const block = el().querySelector('lz-shift-block button') as HTMLButtonElement;
    expect(block).not.toBeNull();
    expect(block.getAttribute('aria-label')).toMatch(/^Draft/);
    expect(el().textContent).not.toContain('LOCKED');
    expect(el().textContent).not.toContain('VOID');
  });

  it('shift block selection toggles without needing a DOM event', async () => {
    await setup(grid());
    const box = el().querySelector('lz-shift-block input[type="checkbox"]') as HTMLInputElement;
    box.click();
    fixture.detectChanges();
    expect(component.selectedShifts.size).toBe(1);
    expect(component.showBulkActions).toBeTrue();
  });

  it('grid scrolls horizontally with a sticky team column', async () => {
    await setup(grid());
    const wrapper = el().querySelector('[role="table"]')?.parentElement as HTMLElement;
    expect(wrapper.classList).toContain('overflow-x-auto');
    const rows = Array.from(el().querySelectorAll('[role="row"]'));
    expect(rows.length).toBeGreaterThan(1);
    for (const row of rows) {
      const first = row.firstElementChild as HTMLElement;
      expect(first.classList).toContain('sticky');
      expect(first.classList).toContain('left-0');
    }
  });

  it('location picker stays in the header meta slot', async () => {
    await setup(grid());
    const select = el().querySelector('lz-page-header [lzHeaderMeta] select') as HTMLSelectElement;
    expect(select).not.toBeNull();
    expect(select.options.length).toBeGreaterThanOrEqual(2);
  });

  it('empty cells offer a labelled add-shift button', async () => {
    await setup(grid());
    const add = el().querySelector('button[aria-label="Add shift for Ana Ruiz on D1"]');
    expect(add).not.toBeNull();
  });

  it('names a bulk schedule after its own day, also west of UTC', async () => {
    await setup(grid());
    const create = spyOn((component as any).scheduleService, 'createSchedule').and.returnValue(of({}));
    spyOn(component, 'loadScheduleData');
    // What toDateString answers west of UTC for a day held as UTC midnight.
    spyOn(Date.prototype, 'toDateString').and.returnValue('Sun Dec 20 2026');
    component.activeCompany = { companyId: 'co-1' };
    component.bulkLocationId = 1;
    component.bulkAreaId = 1;
    component.bulkStartDate = '2026-12-21';
    component.bulkEndDate = '2026-12-21';
    component.bulkStartTime = '09:00';
    component.bulkEndTime = '17:00';
    component.bulkSelectedPeopleIds = new Set([10]);

    await component.createBulkSchedules();

    expect((create.calls.mostRecent().args[1] as any).name).toBe('Bulk schedule for Mon Dec 21 2026');
  });

  it('says why a fixed seat was not removed', async () => {
    await setup(grid());
    component.activeCompany = { companyId: 'co' };
    spyOn(TestBed.inject(ConfirmService), 'ask').and.returnValue(of(true));
    const alert = spyOn(TestBed.inject(ToastrService), 'error');
    component.onDeleteSchedule(1);
    TestBed.inject(HttpTestingController)
      .expectOne(r => r.method === 'DELETE')
      .flush({ code: 'seat_must_be_filled' }, { status: 409, statusText: 'Conflict' });

    expect(alert).toHaveBeenCalledWith('This seat must be filled. Give the shift to somebody else.', undefined, jasmine.anything());
  });

  const refused = (status: number, error: any) => throwError(() => new HttpErrorResponse({ status, error }));

  const reasons: [string, string][] = [
    ['shift_worked', 'Somebody has punched in on this shift. Change its end time and add another shift for whoever covers the rest.'],
    ['shift_ended', 'This shift has ended. It can be voided or given to whoever worked it, not moved or deleted.'],
    ['empty_shift', 'The shift starts and ends at the same time.'],
    ['shift_has_parts', 'Parts of this shift are published or have punches, so it was not deleted. Remove those parts first, or void the shift.'],
  ];
  reasons.forEach(([code, text]) => it(`says why a shift was not saved: ${code}`, async () => {
    await setup(grid());
    component.activeCompany = { companyId: 'co' };
    component.editingSchedule = { scheduleId: 1 } as any;
    const alert = spyOn(TestBed.inject(ToastrService), 'error');
    spyOn((component as any).scheduleService, 'updateSchedule').and.returnValue(refused(409, { code }));

    component.onSaveSchedule({} as any);

    expect(alert).toHaveBeenCalledWith(text, undefined, jasmine.anything());
  }));

  it('says the reason the server gives for not voiding or deleting', async () => {
    await setup(grid());
    component.activeCompany = { companyId: 'co' };
    spyOn(TestBed.inject(ConfirmService), 'ask').and.returnValue(of(true));
    const alert = spyOn(TestBed.inject(ToastrService), 'error');
    component.onDeleteSchedule(1);
    TestBed.inject(HttpTestingController)
      .expectOne(r => r.method === 'DELETE')
      .flush({ errors: ['Requires at least 8 hours between shifts'], warnings: [] }, { status: 400, statusText: 'Bad Request', headers: { 'X-Problem-Codes': 'min_rest:8' } });

    expect(alert).toHaveBeenCalledWith('There must be at least 8 hours between shifts.', undefined, jasmine.anything());
  });

  it('says which shifts were not published and why', async () => {
    await setup(grid());
    component.activeCompany = { companyId: 'co' };
    component.gridData.stats.unpublished = 2;
    const day = new Date(component.currentWeekStart).toISOString();
    const service = (component as any).scheduleService;
    spyOn(service, 'getSchedules').and.returnValue(of([1, 2].map(scheduleId => ({ scheduleId, status: 'unpublished', startDate: day }))));
    spyOn(service, 'updateSchedule').and.callFake((_: string, id: number) => id === 1 ? of({}) : refused(409, { code: 'seat_must_be_filled' }));
    spyOn(component, 'loadScheduleData');
    spyOn(TestBed.inject(ConfirmService), 'ask').and.returnValue(of(true));
    const alert = spyOn(TestBed.inject(ToastrService), 'error');

    component.onPublishAllShifts();
    await new Promise(resolve => setTimeout(resolve));

    expect(alert).toHaveBeenCalledWith(jasmine.stringContaining('This seat must be filled. Give the shift to somebody else.'), undefined, jasmine.anything());
    expect(alert).toHaveBeenCalledWith(jasmine.stringContaining('1 shift(s) were not published'), undefined, jasmine.anything());
  });

  it('says when a bulk change of status was refused, and then reads the schedule again', async () => {
    await setup(grid());
    component.activeCompany = { companyId: 'co' };
    const starts = [new Date(2026, 11, 21, 9), new Date(2026, 11, 22, 9)];
    component.gridData.days = starts.map((startDate) => ({ shifts: [{ personId: 10, startDate }] })) as any;
    component.selectedShifts = new Set(starts.map((s) => `10-${s.getTime()}`));
    const service = (component as any).scheduleService;
    spyOn(service, 'getSchedules').and.returnValue(of(starts.map((s, i) => ({ scheduleId: i + 1, personId: 10, startDate: s.toISOString() }))));
    const update = spyOn(service, 'updateSchedule').and.callFake((_: string, id: number) => id === 1 ? of({}) : refused(409, { code: 'seat_must_be_filled' }));
    const reload = spyOn(component, 'loadScheduleData');
    spyOn(TestBed.inject(ConfirmService), 'ask').and.returnValue(of(true));
    const alert = spyOn(TestBed.inject(ToastrService), 'error');

    component.bulkUpdateStatus('published');
    await new Promise(resolve => setTimeout(resolve));

    expect(update).toHaveBeenCalledTimes(2);
    expect(alert).toHaveBeenCalledOnceWith('This seat must be filled. Give the shift to somebody else.', undefined, jasmine.anything());
    expect(reload).toHaveBeenCalled();
    expect(component.selectedShifts.size).toBe(0);
  });
});
