import { ToastrModule, ToastrService } from 'ngx-toastr';
import { of } from 'rxjs';
import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { provideRouter } from '@angular/router';
import { provideMockStore } from '@ngrx/store/testing';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { ReplacementPanelComponent } from './replacement-panel.component';
import { ScheduleGridAddModalComponent } from './schedule-grid-add-modal.component';
import { ScheduleGridComponent } from './schedule-grid.component';

const start = new Date(Date.UTC(2026, 10, 2, 22));
const end = new Date(Date.UTC(2026, 10, 3, 6));
const ctx = { scheduleId: 55, personId: 10, start, end, locationId: 3, areaId: 4 };

describe('Offering a shift to several people', () => {
  describe('the panel', () => {
    let fixture: ComponentFixture<ReplacementPanelComponent>;
    let panel: ReplacementPanelComponent;
    const element = () => fixture.nativeElement as HTMLElement;
    const button = (text: string) => Array.from(element().querySelectorAll('button')).find(b => b.textContent!.includes(text));

    async function render(inputs: Record<string, unknown>) {
      await TestBed.configureTestingModule({ imports: [ReplacementPanelComponent] }).compileComponents();
      fixture = TestBed.createComponent(ReplacementPanelComponent);
      panel = fixture.componentInstance;
      for (const [name, value] of Object.entries(inputs)) fixture.componentRef.setInput(name, value);
      fixture.detectChanges();
      await fixture.whenStable();
      fixture.detectChanges();
    }

    it('sends to everybody picked, once', async () => {
      await render({ candidates: [{ personId: 1, name: 'Ana' }, { personId: 2, name: 'Luis' }, { personId: 3, name: 'Eva' }] });
      const sent: unknown[] = [];
      panel.offer.subscribe(e => sent.push(e));
      expect(button('Send')!.disabled).toBeTrue();

      const boxes = element().querySelectorAll<HTMLInputElement>('input[type="checkbox"]');
      boxes[0].click();
      boxes[2].click();
      fixture.detectChanges();
      expect(button('Send')!.textContent).toContain('2');
      button('Send')!.click();

      expect(sent).toEqual([{ personIds: [1, 3], channel: 'push' }]);
    });

    it('says who answered what, and lets a yes that waits for the manager be given', async () => {
      await render({
        answers: [
          { personId: 1, name: 'Ana', answer: 'waiting' },
          { personId: 2, name: 'Luis', answer: 'declined' },
          { personId: 3, name: 'Eva', answer: 'asked' },
        ],
      });
      const given: number[] = [];
      panel.assign.subscribe(id => given.push(id));

      expect(element().textContent).toContain('No answer yet');
      expect(element().textContent).toContain('Said no');
      expect(element().textContent).toContain('Said yes, waiting for you');
      button('Give it to Eva')!.click();
      expect(given).toEqual([3]);
      expect(button('Give it to Ana')).toBeUndefined();
    });

    it('says why a yes waits for the manager, and who cannot answer', async () => {
      await render({
        answers: [
          { personId: 1, name: 'Ana', answer: 'asked', why: [{ code: 'weekly_max', blocking: false, hours: 1045.5, limit: 40 }] },
          { personId: 2, name: 'Luis', answer: 'cannot', why: [] },
        ],
      });
      expect(element().textContent).toContain("1,045.5 h that week: the company's most is 40");
      expect(element().textContent).toContain('Their role cannot answer');
    });

    it('tells no candidates apart from still looking', async () => {
      await render({ candidates: [], loading: false });
      expect(element().textContent).toContain('No available candidates');
    });
  });

  describe('the shift dialog', () => {
    function modal(existing: unknown) {
      TestBed.configureTestingModule({ imports: [ScheduleGridAddModalComponent, ToastrModule.forRoot()], providers: [provideHttpClient(), provideHttpClientTesting()] });
      const component = TestBed.createComponent(ScheduleGridAddModalComponent).componentInstance;
      component.existingSchedule = existing as never;
      component.date = new Date(Date.UTC(2026, 10, 2));
      component.ngOnInit();
      const emitted: unknown[] = [];
      component.findReplacementRequest.subscribe(e => emitted.push(e));
      return { component, emitted };
    }

    it('asks about the shift itself, night and all', () => {
      const { component, emitted } = modal({ scheduleId: 55, personId: 10, locationId: 3, areaId: 4, startDate: start, endDate: end });
      component.findReplacement();
      expect(emitted).toEqual([ctx]);
    });

    it('asks to save the shift first when there is none', () => {
      const { component, emitted } = modal(null);
      const alert = spyOn(TestBed.inject(ToastrService), 'warning');
      component.personId = 10;
      component.findReplacement();
      expect(emitted).toEqual([]);
      expect(alert).toHaveBeenCalledWith('Save and publish the shift first, then offer it.');
    });
  });

  describe('the grid', () => {
    let component: ScheduleGridComponent;
    let http: HttpTestingController;
    const last = (part: string) => http.expectOne(r => r.url.endsWith(part));
    const offersUrl = '/replacement-requests/shift/55/offers';

    beforeEach(async () => {
      await TestBed.configureTestingModule({
        imports: [ScheduleGridComponent, ToastrModule.forRoot()],
        providers: [
          provideNoopAnimations(), provideHttpClient(), provideHttpClientTesting(), provideRouter([]),
          provideMockStore({ selectors: [{ selector: selectActiveCompany, value: null }] }),
        ],
      }).compileComponents();
      component = TestBed.createComponent(ScheduleGridComponent).componentInstance;
      component.activeCompany = { companyId: 'c1' } as never;
      spyOn(component, 'loadScheduleData');
      http = TestBed.inject(HttpTestingController);
      component.showAddScheduleModalFlag = true;
      component.handleFindReplacement(ctx);
      http.expectOne(r => r.url.includes('/replacement-candidates')).flush([{ personId: 1, name: 'Ana' }]);
      last(offersUrl).flush({ requestId: null, status: null, offers: [] });
    });

    function send(response: object) {
      component.onOfferCandidates({ personIds: [1, 2], channel: 'push' });
      const create = last('/companies/c1/replacement-requests');
      expect(create.request.body).toEqual({ shiftId: 55 });
      create.flush({ requestId: 9 });
      const notify = last('/replacement-requests/9/notify');
      expect(notify.request.body).toEqual({ personIds: [1, 2], channel: 'push' });
      notify.flush(response);
      last(offersUrl).flush({ requestId: 9, status: 'Open', offers: [{ personId: 1, name: 'Ana', answer: 'waiting' }] });
    }

    it('closes the shift dialog, so that saving it cannot put the old person back', () => {
      expect(component.showAddScheduleModalFlag).toBeFalse();
    });

    it('sends one request to all of them and shows their answers', () => {
      send({ offered: 2, succeeded: 2, failed: 0 });
      expect(component.offerMessage).toBe('Sent to 2.');
      expect(component.offerAnswers.map(a => a.name)).toEqual(['Ana']);
    });

    it('says who did not get the notice', () => {
      send({ offered: 2, succeeded: 1, failed: 1 });
      expect(component.offerMessage).toContain("didn't get the notice");
    });

    it('names who cannot answer, and why', () => {
      send({ offered: 2, succeeded: 0, failed: 2, cannotAnswer: [{ personId: 1, name: 'Ana', reason: 'no_permission' }, { personId: 2, name: 'Luis', reason: 'no_app' }] });
      expect(component.offerMessage).toContain('Their role cannot answer from the phone: Ana.');
      expect(component.offerMessage).toContain('The notice did not reach their phone: Luis. Call them.');
    });

    it('says the shift changed when a yes can no longer be given, and reads the answers again', () => {
      spyOn(TestBed.inject(ConfirmService), 'ask').and.returnValue(of(true));
      assign().flush({ code: 'changed', message: 'x', errors: ['x'] }, { status: 409, statusText: 'Conflict' });
      expect(component.offerMessage).toBe('The shift changed. Offer it again.');
      last(offersUrl).flush({ requestId: 9, status: 'Open', offers: [] });
    });

    it('says when only the rest of a started shift is given', () => {
      component.handleFindReplacement(ctx);
      http.expectOne(r => r.url.includes('/replacement-candidates')).flush([{ personId: 1, name: 'Ana' }]);
      last(offersUrl).flush({ requestId: null, status: null, offers: [], isRest: true });
      const confirm = spyOn(TestBed.inject(ConfirmService), 'ask').and.returnValue(of(false));
      component.onAssignCandidate(1);
      expect(confirm.calls.mostRecent().args[0].message).toContain('only what is left of it');
    });

    it('says a draft has to be published first', () => {
      component.onOfferCandidates({ personIds: [1], channel: 'push' });
      last('/companies/c1/replacement-requests').flush({ requestId: 9 });
      last('/notify').flush('Publish the shift before offering it.', { status: 409, statusText: 'Conflict' });
      expect(component.offerMessage).toBe('Publish the shift before offering it.');
      expect(component.offerBusy).toBeFalse();
    });

    function assign() {
      component.onAssignCandidate(1);
      last('/companies/c1/replacement-requests').flush({ requestId: 9 });
      const accept = last('/replacement-requests/9/accept');
      expect(accept.request.body).toEqual({ personId: 1, acceptWarnings: false });
      return accept;
    }

    it('gives the shift itself to somebody, without making a second one', () => {
      spyOn(TestBed.inject(ConfirmService), 'ask').and.returnValue(of(true));
      assign().flush({ requestId: 9 });
      expect(component.showReplacementPanel).toBeFalse();
      expect(component.loadScheduleData).toHaveBeenCalled();
      http.expectNone(r => r.method === 'POST' && r.url.endsWith('/schedules'));
    });

    it('shows the rule warnings and gives it only if the manager still says so', () => {
      const confirm = spyOn(TestBed.inject(ConfirmService), 'ask').and.returnValue(of(true));
      assign().flush({ errors: [], warnings: ['Would exceed maximum weekly hours of 40'] }, { status: 409, statusText: 'Conflict', headers: { 'X-Problem-Codes': 'max_weekly:40' } });
      expect(confirm.calls.mostRecent().args[0].message).toContain('over 40 hours in the week');
      const again = last('/replacement-requests/9/accept');
      expect(again.request.body).toEqual({ personId: 1, acceptWarnings: true });
      again.flush({ requestId: 9 });
      expect(component.showReplacementPanel).toBeFalse();
    });

    it('says why the shift cannot be given', () => {
      spyOn(TestBed.inject(ConfirmService), 'ask').and.returnValue(of(true));
      assign().flush({ message: 'This person has approved time off.', errors: ['This person has approved time off.'] }, { status: 409, statusText: 'Conflict', headers: { 'X-Problem-Codes': 'person_time_off' } });
      expect(component.offerMessage).toContain('approved time off');
      expect(component.showReplacementPanel).toBeTrue();
    });
  });
});
