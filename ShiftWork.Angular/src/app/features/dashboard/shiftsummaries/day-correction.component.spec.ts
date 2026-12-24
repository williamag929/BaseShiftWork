import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Subject, of, throwError } from 'rxjs';
import { DayCorrectionComponent } from './day-correction.component';
import { LocationService } from 'src/app/core/services/location.service';
import { PeopleService } from 'src/app/core/services/people.service';
import { PermissionService } from 'src/app/core/services/permission.service';
import { SummaryShiftService } from 'src/app/core/services/summary-shift.service';
import { TimesheetDay, TimesheetDayService } from 'src/app/core/services/timesheet-day.service';

describe('DayCorrectionComponent', () => {
  let fixture: ComponentFixture<DayCorrectionComponent>;
  let c: DayCorrectionComponent;
  let days: jasmine.SpyObj<TimesheetDayService>;
  let approvals: jasmine.SpyObj<SummaryShiftService>;
  let allowed: string[];
  let closed: boolean[];

  const day = (over: Partial<TimesheetDay> = {}): TimesheetDay => ({
    personId: 5, personName: 'Luis Vega', day: '2027-01-05', version: 'v1', corrections: [], answers: [],
    shifts: [{ clockInId: 'a', clockOutId: 'b', locationId: 1, start: '07:00', end: '19:00', breakMinutes: 30, breakAutoDeducted: true, workedMinutes: 690, issue: 'auto-clock-out' }], ...over
  });
  const page = () => fixture.nativeElement as HTMLElement;
  const button = (text: string) => Array.from(page().querySelectorAll('button')).find(b => b.textContent!.trim() === text)!;

  async function open(personId: number | null = 5) {
    fixture = TestBed.createComponent(DayCorrectionComponent);
    c = fixture.componentInstance;
    c.companyId = '77';
    c.personId = personId;
    c.day = '2027-01-05';
    closed = [];
    c.closed.subscribe(saved => closed.push(saved));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  const field = { reason: '[name=reason]', end: 'fieldset label:nth-of-type(3) input', pause: 'fieldset label:nth-of-type(4) input' };

  async function type(name: keyof typeof field, value: string) {
    const input = page().querySelector<HTMLInputElement>(field[name])!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    await fixture.whenStable();
  }

  beforeEach(async () => {
    allowed = ['shift-summary-approvals.update'];
    days = jasmine.createSpyObj('TimesheetDayService', ['get', 'correct']);
    days.get.and.callFake(() => of(day()));
    days.correct.and.callFake(() => of(day({ version: 'v2' })));
    approvals = jasmine.createSpyObj('SummaryShiftService', ['upsertApproval']);
    approvals.upsertApproval.and.returnValue(of({}));
    await TestBed.configureTestingModule({
      imports: [DayCorrectionComponent],
      providers: [
        { provide: TimesheetDayService, useValue: days },
        { provide: SummaryShiftService, useValue: approvals },
        { provide: PermissionService, useValue: { hasPermission: (p: string) => allowed.includes(p) } },
        { provide: LocationService, useValue: { getLocations: () => of([{ locationId: 1, name: '1633 Broadway' }, { locationId: 2, name: '145 Broome St' }]) } },
        { provide: PeopleService, useValue: { getPeople: () => of([{ personId: 5, name: 'Luis Vega' }]) } }
      ]
    }).compileComponents();
  });

  afterEach(() => page().querySelector('dialog')?.close());

  const photos = (inUrl: string | null) => day({ shifts: [{ ...day().shifts[0], photos: [{ punch: 'clockin', photoUrl: inUrl }, { punch: 'clockout', photoUrl: null }] }] });
  const thumbnail = () => page().querySelector<HTMLImageElement>('[data-photo] img');

  it('shows the photo of each punch, with alt text, and says when there is none', async () => {
    days.get.and.callFake(() => of(photos('https://photos/in.jpg')));
    await open();
    expect(thumbnail()!.src).toBe('https://photos/in.jpg');
    expect(thumbnail()!.alt).toBe('Photo at clock-in, Luis Vega');
    expect(page().textContent).toContain('No photo');
  });

  // Pay comes out of these minutes.
  it('sends whole break minutes, never a refused fraction', async () => {
    await open();
    await type('pause', '7.5');
    c.reason = 'Took that break';
    await c.save(false);
    expect(days.correct.calls.mostRecent().args[5][0].breakMinutes).toBe(8);
  });

  it('shows no photo row when neither punch has a photo', async () => {
    days.get.and.callFake(() => of(photos(null)));
    await open();
    expect(page().querySelector('[data-photo]')).toBeNull();
    expect(page().textContent).not.toContain('No photo');
  });

  it('loads a photo only when it is near the screen', async () => {
    days.get.and.callFake(() => of(photos('https://photos/in.jpg')));
    await open();
    expect(thumbnail()!.getAttribute('loading')).toBe('lazy');
  });

  it('says when the photo was taken if the time was corrected', async () => {
    days.get.and.callFake(() => of(day({ shifts: [{ ...day().shifts[0], photos: [{ punch: 'clockin', photoUrl: 'https://photos/in.jpg', takenAt: '07:12' }] }] })));
    await open();
    expect(page().querySelector('[data-photo]')!.textContent).toMatch(/Photo taken at 7:12\sAM/);
  });

  it('opens a photo larger from a button and closes it without closing the day', async () => {
    days.get.and.callFake(() => of(photos('https://photos/in.jpg')));
    await open();
    thumbnail()!.closest('button')!.click();
    fixture.detectChanges();
    const large = page().querySelector<HTMLDialogElement>('dialog[data-large]')!;
    expect(large.open).toBeTrue();
    expect(large.querySelector('img')!.alt).toBe('Photo at clock-in, Luis Vega');
    button('Close photo').click();
    fixture.detectChanges();
    expect(large.open).toBeFalse();
    expect(closed).toEqual([]);
  });

  it('says when a photo cannot be loaded', async () => {
    days.get.and.callFake(() => of(photos('https://photos/gone.jpg')));
    await open();
    thumbnail()!.dispatchEvent(new Event('error'));
    fixture.detectChanges();
    expect(thumbnail()).toBeNull();
    expect(page().textContent).toContain("The photo couldn't be loaded");
  });

  it('lets a person correct their own day but not approve it when somebody else can', async () => {
    days.get.and.callFake(() => of(day({ ownApproval: 'another' })));
    await open();
    expect(button('Save and approve')).toBeUndefined();
    expect(button('Save')).toBeDefined();
    expect(page().textContent).toContain('someone else has to approve them');
  });

  it('says the record will show it when nobody else can approve', async () => {
    days.get.and.callFake(() => of(day({ ownApproval: 'self' })));
    await open();
    expect(button('Save and approve')).toBeDefined();
    expect(page().textContent).toContain('Nobody else can approve your hours');
  });

  it('needs a change and a reason, then saves and approves the day', async () => {
    await open();
    expect(page().textContent).toContain('Nobody clocked out');
    await type('reason', 'Olvidó salir');
    expect(button('Save and approve').disabled).toBeTrue();
    await type('end', '15:30');
    expect(c.hours(c.shifts[0])).toBe(8);

    await c.save(true);

    const [company, person, on, version, reason, shifts] = days.correct.calls.mostRecent().args;
    expect([company, person, on, version, reason, shifts[0].start, shifts[0].end]).toEqual(['77', 5, '2027-01-05', 'v1', 'Olvidó salir', '07:00', '15:30']);
    expect(approvals.upsertApproval).toHaveBeenCalledOnceWith('77', { personId: 5, day: '2027-01-05', status: 'approved' });
    expect(closed).toEqual([true]);
  });

  it('says which break was typed, also when it is the one already shown, and keeps it when the times change', async () => {
    days.get.and.callFake(() => of(day({ shifts: [{ ...day().shifts[0], breakByRule: true }] })));
    await open();

    await type('pause', '30');
    await type('end', '12:00');
    await type('reason', 'Olvidó salir');

    expect(c.shifts[0].breakMinutes).toBe(30);
    await c.save(false);
    expect(days.correct.calls.mostRecent().args[5][0]).toEqual(jasmine.objectContaining({ breakMinutes: 30, breakTyped: true }));
  });

  it('offers only saving to someone who cannot approve', async () => {
    allowed = [];
    await open();
    expect(button('Save and approve')).toBeUndefined();
    expect(button('Save')).toBeDefined();
  });

  it('keeps what was typed and explains it when the server refuses', async () => {
    days.correct.and.returnValue(throwError(() => ({ status: 400, error: { code: 'overlap' } })));
    await open();
    await type('end', '15:30');
    await type('reason', 'Olvidó salir');
    await c.save(true);
    fixture.detectChanges();

    expect(page().querySelector('[role=alert]')!.textContent).toContain('Two shifts overlap');
    expect(c.shifts[0].end).toBe('15:30');
    expect(approvals.upsertApproval).not.toHaveBeenCalled();
    expect(closed).toEqual([]);
  });

  it('says so when the times were saved but not approved', async () => {
    approvals.upsertApproval.and.returnValue(throwError(() => ({ status: 409 })));
    await open();
    await type('end', '15:30');
    await type('reason', 'Olvidó salir');
    await c.save(true);
    fixture.detectChanges();
    expect(page().querySelector('[role=alert]')!.textContent).toContain('times were saved');
    c.close();
    expect(closed).toEqual([true]);
  });

  it('adds hours for a day without punches, after choosing the person', async () => {
    days.get.and.callFake(() => of(day({ shifts: [] })));
    await open(null);
    expect(days.get).not.toHaveBeenCalled();
    c.personId = 5;
    c.load();
    expect(c.shifts).toEqual([{ clockInId: null, clockOutId: null, locationId: null, start: '', end: '', breakMinutes: null }]);
  });

  it('offers the planned hours when nothing was clocked', async () => {
    days.get.and.callFake(() => of(day({ shifts: [] })));
    await open();
    c.planned = { start: '07:00', end: '15:00', locationId: 2 };
    c.load();
    c.reason = 'Trabajó sin marcar';
    expect([c.shifts[0].start, c.shifts[0].end, c.shifts[0].locationId, c.ready]).toEqual(['07:00', '15:00', 2, true]);
  });

  it('ignores a late answer about somebody else', async () => {
    await open();
    const slow = new Subject<TimesheetDay>();
    days.get.and.returnValue(slow);
    c.load();
    days.get.and.callFake(() => of(day({ personName: 'Marta Ríos' })));
    c.load();
    slow.next(day({ personName: 'Luis Vega' }));
    expect(c.data!.personName).toBe('Marta Ríos');
  });

  it('asks before Esc throws the changes away', async () => {
    await open();
    await type('end', '15:30');
    const confirm = spyOn(TestBed.inject(ConfirmService), 'ask').and.returnValue(of(false));
    c.close(new Event('cancel'));
    expect(closed).toEqual([]);
    confirm.and.returnValue(of(true));
    c.close(new Event('cancel'));
    expect(closed).toEqual([false]);
  });

  it('counts a shift past midnight', async () => {
    await open();
    expect(c.hours({ ...c.shifts[0], start: '22:00', end: '06:00', breakMinutes: 0 })).toBe(8);
    expect(c.hours({ ...c.shifts[0], end: null })).toBeNull();
  });

  it('shows what the person answered at the punches of the day', async () => {
    days.get.and.callFake(() => of(day({ answers: [
      { at: '15:30', question: 'Were you hurt today?', answer: 'No' },
      { at: '15:30', question: null, answer: 'All good' }
    ] })));
    await open();
    const answers = page().querySelector('[data-answers]')!.textContent!;
    expect(answers).toContain('Were you hurt today?');
    expect(answers).toMatch(/3:30\sPM/);
    expect(answers).toContain('Deleted question');
    expect(answers).toContain('All good');
  });

  it('shows who changed the day, when and why', async () => {
    days.get.and.callFake(() => of(day({ corrections: [{ at: '2027-01-06T15:00:00Z', by: 'Marta Ríos', reason: 'Olvidó salir', before: '07:00–19:00', after: '07:00–15:30' }] })));
    await open();
    expect(page().textContent).toContain('Marta Ríos');
    expect(page().textContent).toMatch(/7:00\sAM–3:30\sPM/);
  });

  it('says on each shift when a punch arrived late or had its time corrected', async () => {
    days.get.and.callFake(() => of(day({ shifts: [{ ...day().shifts[0], notes: [
      { punch: 'clockin', clockCorrectedMinutes: -180, arrivedLateHours: 5 },
      { punch: 'clockout', clockCorrectedMinutes: null, arrivedLateHours: 2 }
    ] }] })));
    await open();
    const text = page().querySelector('fieldset')!.textContent!.replace(/\s+/g, ' ');
    expect(text).toContain("Clock-in: the phone's clock was wrong; the time was corrected by 180 min");
    expect(text).toContain('The clock-in was received 5 h after it was made');
    expect(text).toContain('The clock-out was received 2 h after it was made');
    expect(text).not.toContain('Clock-out: the phone');
    const notes = page().querySelectorAll('fieldset [data-test="note"]');
    expect(notes.length).toBe(3);
    notes.forEach(n => expect(n.querySelector('mat-icon')!.textContent!.trim()).toBe('info'));
  });

  for (const [code, says] of [['long', 'longer than 16 hours'], ['overnight', 'past midnight and the schedule did not plan that']]) {
    it(`takes a second, separate yes when the server doubts the hours (${code})`, async () => {
      days.correct.and.returnValues(throwError(() => ({ status: 400, error: { code } })), of(day({ version: 'v2' })));
      await open();
      await type('end', '15:30');
      await type('reason', 'Olvidó salir');
      await c.save(true);
      fixture.detectChanges();

      expect(page().querySelector('[role=alert]')!.textContent).toContain(says);
      expect(days.correct.calls.mostRecent().args[6]).toBeFalse();
      expect(approvals.upsertApproval).not.toHaveBeenCalled();

      button('Yes, the times are right').click();
      await fixture.whenStable();
      expect(days.correct.calls.mostRecent().args[6]).toBeTrue();
      expect(approvals.upsertApproval).toHaveBeenCalledTimes(1);
    });
  }

  it('drops the question when the day is read again', async () => {
    days.correct.and.returnValue(throwError(() => ({ status: 400, error: { code: 'long' } })));
    await open();
    await type('end', '15:30');
    await type('reason', 'Olvidó salir');
    await c.save(false);
    days.get.and.callFake(() => of(day({ version: 'v2', shifts: [{ ...day().shifts[0], end: '15:30' }] })));
    c.load();
    fixture.detectChanges();
    expect(button('Yes, the times are right')).toBeUndefined();
  });

  it('asks again when the times change after the question', async () => {
    days.correct.and.returnValue(throwError(() => ({ status: 400, error: { code: 'long' } })));
    await open();
    await type('end', '15:30');
    await type('reason', 'Olvidó salir');
    await c.save(false);
    fixture.detectChanges();
    await type('end', '16:00');
    expect(button('Yes, the times are right')).toBeUndefined();
  });

  it('lets the company\'s rule decide a break again once the times are changed', async () => {
    days.get.and.callFake(() => of(day({ shifts: [{ ...day().shifts[0], breakByRule: true }] })));
    await open();
    const shown = () => page().querySelector<HTMLInputElement>('fieldset label:nth-of-type(4) input')!.value;
    expect(shown()).toBe('30');

    await type('end', '12:00');

    expect([c.shifts[0].breakMinutes, shown()]).toEqual([null, '']);
    expect(page().textContent).toContain('decides the break when you save');

    await type('end', '19:00');

    expect(c.shifts[0].breakMinutes).toBe(30);
  });
});
