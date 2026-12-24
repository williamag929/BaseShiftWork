import { TestBed } from '@angular/core/testing';
import { ScheduleConflictModalComponent } from './schedule-conflict-modal.component';

describe('ScheduleConflictModalComponent', () => {
  it('writes the planned time as the site clock has it, without naming a zone', () => {
    const modal = TestBed.runInInjectionContext(() => TestBed.createComponent(ScheduleConflictModalComponent)).componentInstance;
    const year = new Date().getFullYear();
    expect(modal.fmtUTC(new Date(Date.UTC(year, 11, 24, 15)))).toMatch(/^Dec 24, 3:00\sPM$/);
  });
});
