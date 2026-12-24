import { ToastrModule, ToastrService } from 'ngx-toastr';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';

import { ScheduleGridAddModalComponent } from './schedule-grid-add-modal.component';

describe('ScheduleGridAddModalComponent', () => {
  function reportSickOffered(mayReport: boolean): boolean {
    TestBed.configureTestingModule({
      imports: [ScheduleGridAddModalComponent, ToastrModule.forRoot()],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const fixture = TestBed.createComponent(ScheduleGridAddModalComponent);
    fixture.componentInstance.canReportSick = mayReport;
    fixture.componentInstance.existingSchedule = { personId: 1, locationId: 1, areaId: 1, startDate: new Date(), endDate: new Date() } as any;
    fixture.componentInstance.menuOpen = true;
    fixture.detectChanges();
    const buttons = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('button'));
    return buttons.some(b => b.textContent?.trim() === 'Report sick');
  }

  it('offers the sick report to who may correct times', () => {
    expect(reportSickOffered(true)).toBeTrue();
  });

  it('does not offer it to anybody else', () => {
    expect(reportSickOffered(false)).toBeFalse();
  });
});
