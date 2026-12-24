import { of, throwError } from 'rxjs';
import { ScheduleGridComponent } from './schedule-grid.component';

describe('time off asked from the schedule', () => {
  const save = (answer: any) => {
    const toastr = jasmine.createSpyObj('ToastrService', ['success', 'error']);
    const grid = { toastr, activeCompany: { companyId: 'c1' }, timeOffRequestService: { createTimeOffRequest: () => answer }, closeTimeOffModal: () => {}, loadScheduleData: () => {} };
    ScheduleGridComponent.prototype.onSaveTimeOffRequest.call(grid as any, {} as any);
    return toastr;
  };

  it('says why it was refused for somebody else', () => {
    const toastr = save(throwError(() => ({ status: 403 })));
    expect(toastr.error.calls.mostRecent().args[0]).toContain('only for yourself');
  });

  it('says that it was sent', () => {
    expect(save(of({})).success).toHaveBeenCalled();
  });
});
