import { NO_ERRORS_SCHEMA } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideMockStore } from '@ngrx/store/testing';
import { of, throwError } from 'rxjs';
import { PeopleService } from 'src/app/core/services/people.service';
import { PtoService } from 'src/app/core/services/pto.service';
import { TimeOffRequestService } from 'src/app/core/services/time-off-request.service';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { TimeOffApprovalsComponent } from './time-off-approvals.component';

describe('TimeOffApprovalsComponent', () => {
  let fixture: ComponentFixture<TimeOffApprovalsComponent>;
  let component: TimeOffApprovalsComponent;
  let requests: jasmine.SpyObj<TimeOffRequestService>;
  let said: jasmine.Spy;

  const row = (timeOffRequestId: number, status: string) => ({
    timeOffRequestId, personId: 7, personName: 'Luis', type: 'PTO', status, hoursRequested: 8, isPartialDay: false,
    startDate: '2027-01-11T00:00:00Z', endDate: '2027-01-11T00:00:00Z', createdAt: '2027-01-01T12:00:00Z'
  });
  const buttons = () => Array.from(fixture.nativeElement.querySelectorAll('button.btn-undo')) as HTMLButtonElement[];

  beforeEach(async () => {
    requests = jasmine.createSpyObj('TimeOffRequestService', ['getTimeOffRequests', 'approveTimeOffRequest', 'undoTimeOffRequest']);
    requests.getTimeOffRequests.and.returnValue(of([row(1, 'Approved'), row(2, 'Pending')] as any));
    await TestBed.configureTestingModule({
      imports: [TimeOffApprovalsComponent],
      providers: [
        provideMockStore({ selectors: [{ selector: selectActiveCompany, value: { companyId: 'c1' } }] }),
        { provide: TimeOffRequestService, useValue: requests },
        { provide: PeopleService, useValue: { getPeople: () => of([]) } },
        { provide: PtoService, useValue: { getBalance: () => of({ balance: 40 }) } }
      ],
      schemas: [NO_ERRORS_SCHEMA]
    }).compileComponents();
    fixture = TestBed.createComponent(TimeOffApprovalsComponent);
    component = fixture.componentInstance;
    said = spyOn((component as any).snackBar, 'open');
    fixture.detectChanges();
  });

  it('offers undo on approved requests only, and asks first', () => {
    expect(buttons().length).toBe(1);
    const ask = spyOn(window, 'confirm').and.returnValue(false);

    buttons()[0].click();

    expect(ask).toHaveBeenCalled();
    expect(requests.undoTimeOffRequest).not.toHaveBeenCalled();
  });

  it('undoes with the note as the reason, and says whose the shift is now', () => {
    spyOn(window, 'confirm').and.returnValue(true);
    requests.undoTimeOffRequest.and.returnValue(of({ timeOffRequestId: 1, status: 'Cancelled', givenAway: [{ start: '2027-01-11T07:00:00Z', personName: 'Bea Rojas' }] }));
    component.noteText[1] = 'Came to work';

    buttons()[0].click();

    expect(requests.undoTimeOffRequest).toHaveBeenCalledWith('c1', 1, 'Came to work');
    const words = said.calls.mostRecent().args[0] as string;
    expect(words).toContain('Approval undone');
    expect(words).toMatch(/Their shift on Mon.*11.* is already Bea Rojas's\./);
    expect(component.requests.map((r) => r.timeOffRequestId)).toEqual([1, 2]);
  });

  it('says that it could not be undone and reads the list again', () => {
    spyOn(window, 'confirm').and.returnValue(true);
    requests.undoTimeOffRequest.and.returnValue(throwError(() => new Error('409')));
    requests.getTimeOffRequests.calls.reset();

    buttons()[0].click();

    expect(said.calls.mostRecent().args[0]).toContain('Failed to undo');
    expect(requests.getTimeOffRequests).toHaveBeenCalled();
  });
});
