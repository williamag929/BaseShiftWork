import { AfterViewInit, Component, ElementRef, EventEmitter, Input, OnDestroy, OnInit, Output, ViewChild } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { PayrollExportService, PayrollPreview, PayrollQuery, PayrollReason, PayrollShape, PayrollTimeOff } from 'src/app/core/services/payroll-export.service';
import { PayPeriods } from 'src/app/core/services/summary-shift.service';
import { Location } from 'src/app/core/models/location.model';
import { LzButtonDirective } from 'src/app/shared/ui/button/lz-button.directive';

/** What was chosen, kept by the page so it survives a visit to a day that needs fixing. */
export interface PayrollChoice {
  period: 'previous' | 'current' | 'custom';
  from: string;
  to: string;
  shape: PayrollShape;
  locationId: number | null;
}

/** punches: the clock times are what needs fixing, not the approval. */
export interface PayrollDay { personId: number; day: string; punches: boolean; }

/** The server refuses anything longer. */
const MAX_DAYS = 93;

@Component({
  selector: 'app-payroll-export',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink, LzButtonDirective],
  templateUrl: './payroll-export.component.html',
  // The build drops Tailwind's backdrop: colour when it has transparency.
  styles: 'dialog::backdrop { background: color-mix(in srgb, var(--lz-ink) 50%, transparent); }'
})
export class PayrollExportComponent implements OnInit, AfterViewInit, OnDestroy {
  @Input({ required: true }) companyId = '';
  @Input() periods: PayPeriods | null = null;
  @Input() sites: Location[] = [];
  @Input({ required: true }) choice!: PayrollChoice;
  @Output() closed = new EventEmitter<void>();
  @Output() openDay = new EventEmitter<PayrollDay>();
  @ViewChild('dialog') dialog!: ElementRef<HTMLDialogElement>;

  preview: PayrollPreview | null = null;
  loading = false;
  downloading = false;
  problem: 'range' | 'load' | 'download' | 'changed' | null = null;
  private asking?: Subscription;

  constructor(private payroll: PayrollExportService) {}

  ngOnInit(): void {
    if (!this.periods && this.choice.period !== 'custom') this.choice.period = 'custom';
    this.load();
  }

  ngAfterViewInit(): void {
    this.dialog.nativeElement.showModal();
  }

  ngOnDestroy(): void {
    this.asking?.unsubscribe();
  }

  get query(): PayrollQuery {
    const { period, shape, locationId } = this.choice;
    const days = period === 'custom' || !this.periods ? { start: this.choice.from, end: this.choice.to } : this.periods[period];
    return { from: days.start, to: days.end, shape, locationId };
  }

  load(): void {
    this.asking?.unsubscribe();
    this.preview = null;
    this.problem = null;
    this.loading = false;
    const query = this.query;
    const length = (Date.parse(query.to) - Date.parse(query.from)) / 86_400_000;
    if (!(length >= 0 && length < MAX_DAYS)) {
      this.problem = 'range';
      return;
    }
    this.loading = true;
    this.asking = this.payroll.preview(this.companyId, query).subscribe({
      next: p => { this.preview = p; this.loading = false; },
      error: () => { this.problem = 'load'; this.loading = false; }
    });
  }

  download(): void {
    if (!this.preview || this.downloading) return;
    const { fileName: name, fingerprint } = this.preview;
    this.downloading = true;
    this.problem = null;
    this.payroll.file(this.companyId, this.query, fingerprint).subscribe({
      next: blob => {
        const url = URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = url;
        link.download = name;
        document.body.appendChild(link);
        link.click();
        link.remove();
        URL.revokeObjectURL(url);
        this.downloading = false;
      },
      error: (error: { status?: number }) => {
        this.downloading = false;
        if (error.status !== 409) {
          this.problem = 'download';
          return;
        }
        this.load();
        this.problem = 'changed';
      }
    });
  }

  typeNames(types: string[]): string {
    return types.map(t => this.timeOffType(t)).join(', ');
  }

  names(people: { personName: string }[]): string {
    return people.map(p => p.personName).join(', ');
  }

  needsPunches(reason: PayrollReason): boolean {
    return reason !== 'waiting' && reason !== 'changed';
  }

  reasonLabel(reason: PayrollReason): string {
    return {
      waiting: $localize`:@@payroll.reason_waiting:Waiting for approval`,
      changed: $localize`:@@shift_summaries.changed_after_approval:Changed after approval`,
      open: $localize`:@@shift_summaries.issue_open:Still working`,
      'missing-clock-out': $localize`:@@shift_summaries.issue_no_out:No clock-out`,
      'missing-clock-in': $localize`:@@shift_summaries.issue_no_in:No clock-in`,
      'break-took-all': $localize`:@@payroll.reason_break_took_all:The automatic break took all of it`,
      'no-hours': $localize`:@@payroll.reason_no_hours:No hours`,
    }[reason];
  }

  timeOffType(type: string): string {
    return ({
      vacation: $localize`:@@payroll.type_vacation:Vacation`,
      sick: $localize`:@@payroll.type_sick:Sick`,
      pto: $localize`:@@payroll.type_pto:Paid time off`,
      unpaid: $localize`:@@payroll.type_unpaid:Unpaid`,
      personal: $localize`:@@payroll.type_personal:Personal`,
      timeoff: $localize`:@@schedule_grid.avail_timeoff:Time off`,
    } as Record<string, string>)[type.toLowerCase()] ?? type;
  }

  timeOffReason(reason: PayrollTimeOff['reason']): string {
    return {
      unpaid: $localize`:@@payroll.off_unpaid:not paid`,
      'not-paid-setting': $localize`:@@payroll.off_not_paid_setting:not paid by your company's settings`,
      'hours-unknown': $localize`:@@payroll.off_hours_unknown:the data does not say how many hours fall in this period`,
      'sick-no-request': $localize`:@@payroll.off_sick_no_request:reported sick, no approved request`,
      'off-no-request': $localize`:@@payroll.off_off_no_request:reported off, no approved request`,
    }[reason];
  }

  /** Reported absences reach the file only as a request somebody has approved. */
  needsRequest(off: PayrollTimeOff[]): boolean {
    return off.some(t => t.reason.endsWith('-no-request'));
  }

  close(event?: Event): void {
    event?.preventDefault();
    this.dialog.nativeElement.close();
    this.closed.emit();
  }
}
