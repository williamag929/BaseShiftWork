import { of, throwError } from 'rxjs';
import { ScheduleGridComponent } from './schedule-grid.component';

describe('time off asked from the schedule', () => {
  const save = (answer: any) => {
    const grid = { activeCompany: { companyId: 'c1' }, timeOffRequestService: { createTimeOffRequest: () => answer }, closeTimeOffModal: () => {}, loadScheduleData: () => {} };
    ScheduleGridComponent.prototype.onSaveTimeOffRequest.call(grid as any, {} as any);
  };

  it('says why it was refused for somebody else', () => {
    const said = spyOn(window, 'alert');
    save(throwError(() => ({ status: 403 })));
    expect(said.calls.mostRecent().args[0]).toContain('only for yourself');
  });

  it('says that it was sent', () => {
    const said = spyOn(window, 'alert');
    save(of({}));
    expect(said).toHaveBeenCalled();
  });
});
