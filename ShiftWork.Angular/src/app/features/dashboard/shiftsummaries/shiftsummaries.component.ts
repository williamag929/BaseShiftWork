import { TimePipe } from 'src/app/shared/times';
import { Component, OnInit } from '@angular/core';
import { FormBuilder, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { FormsModule } from '@angular/forms';
import { Observable, of } from 'rxjs';
import { finalize, shareReplay, tap } from 'rxjs/operators';
import { PayPeriod, PayPeriods, SummaryShift, SummaryShiftService } from 'src/app/core/services/summary-shift.service';
import { LocationService } from 'src/app/core/services/location.service';
import { PeopleService } from 'src/app/core/services/people.service';
import { Location } from 'src/app/core/models/location.model';
import { People } from 'src/app/core/models/people.model';
import { Company } from 'src/app/core/models/company.model';
import { CommonModule } from '@angular/common';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { Store } from '@ngrx/store';
import { AppState } from 'src/app/store/app.state';
import { PermissionService } from 'src/app/core/services/permission.service';
import { DayCorrectionComponent } from './day-correction.component';
import { RefusedPunchesComponent } from './refused-punches.component';
import { PayrollChoice, PayrollDay, PayrollExportComponent } from './payroll-export.component';

export interface PersonTotals { personId: number; personName: string; regular: number; overtime: number; total: number; toReview: number; }

@Component({
  selector: 'app-shiftsummaries',
  templateUrl: './shiftsummaries.component.html',
  styleUrls: ['./shiftsummaries.component.css'],
  standalone: true,
  imports: [TimePipe, ReactiveFormsModule, FormsModule, CommonModule, DayCorrectionComponent, RefusedPunchesComponent, PayrollExportComponent]
})
export class ShiftsummariesComponent implements OnInit {

  readonly unknownName = $localize`:@@shiftsummaries.unknown:Unknown`;

  filterForm: FormGroup = this.fb.group({
    startDate: [new Date().toISOString().substring(0, 10)],
    endDate: [new Date().toISOString().substring(0, 10)],
    locationId: [null],
    personId: [null]
  });
  shifts$: Observable<SummaryShift[]> = of([]);
  locations$: Observable<Location[]> = of([]);
  people$: Observable<People[]> = of([]);
  activeCompany$: Observable<any>;
  activeCompany: any;
  loading = false;

  // UI state
  actionError: 'unfinished' | 'own' | 'failed' | null = null;
  /** Days of your own that a bulk approval passed over. */
  ownLeftOut = 0;
  viewMode: 'cards' | 'table' = 'cards';
  shiftsList: SummaryShift[] = [];
  exportApprovedOnly = true;
  bulkStatus: 'not_shifted'|'shifted'|'approved'|'avoid' = 'approved';
  payPeriods: PayPeriods | null = null;
  correcting: { personId: number | null; day: string } | null = null;
  payroll: PayrollChoice | null = null;
  payrollOpen = false;
  private selectedKeys = new Set<string>();
  private saving = 0;
  /** The days the rows on screen belong to; the form may already say something else. */
  private shown = { startDate: '', endDate: '' };
  private hoursChanged = false;
  readonly statusOptions: Array<{ value: 'not_shifted'|'shifted'|'approved'|'avoid'; label: string }> = [
    { value: 'not_shifted', label: $localize`:@@shift_summaries.status_not_shifted:Not Shifted` },
    { value: 'shifted', label: $localize`:@@shift_summaries.status_shifted:Shifted` },
    { value: 'approved', label: $localize`:@@status.approved:Approved` },
    { value: 'avoid', label: $localize`:@@shift_summaries.status_avoid:Avoid` },
  ];

  constructor(
    private fb: FormBuilder,
    private summaryShiftService: SummaryShiftService,
    private locationService: LocationService,
    private peopleService: PeopleService,
    private store: Store<AppState>,
    private permissions: PermissionService
  ) {

    this.activeCompany$ = this.store.select(selectActiveCompany);

    this.activeCompany$.subscribe((company: any) => {
      if (company) {
        this.activeCompany = company;
        console.log('Active company set:', this.activeCompany);
      } else {
        console.log('No active company found');
      }
    });

  }

  ngOnInit(): void {
    this.activeCompany$.subscribe((company: { companyId: string }) => {
      if (company) {
        this.activeCompany = company;
        console.log('Active company set:', this.activeCompany);
        this.loading = true;
        this.activeCompany = company;
        this.locations$ = this.locationService.getLocations(company.companyId);
        this.people$ = this.peopleService.getPeople(company.companyId, 1, 1000);
        this.summaryShiftService.getPayPeriods(company.companyId).subscribe({ next: p => this.payPeriods = p, error: () => this.payPeriods = null });
        this.getShifts();
        this.loading = false;
      }
    });
  }


  getShifts(): void {
    this.ownLeftOut = 0;
    this.load();
  }

  private load(): void {
    if (this.filterForm.valid && this.activeCompany) {
      const { startDate, endDate, locationId, personId } = this.filterForm.value;
      this.shifts$ = this.summaryShiftService.getSummaryShifts(
        this.activeCompany.companyId,
        startDate,
        endDate,
        locationId,
        personId
      ).pipe(
        tap(list => {
          this.shiftsList = list || [];
          this.shown = { startDate, endDate };
          // prune selections no longer present
          const valid = new Set(this.shiftsList.map(s => this.selectionKey(s)));
          this.selectedKeys.forEach(k => { if (!valid.has(k)) this.selectedKeys.delete(k); });
        }),
        shareReplay(1)
      );
    }
  }

  get canCorrect(): boolean {
    return this.permissions.hasPermission('shift-events.update');
  }

  correct(shift: SummaryShift): void {
    this.correcting = { personId: shift.personId, day: shift.day.substring(0, 10) };
  }

  addHours(): void {
    this.correcting = { personId: null, day: this.filterForm.value.startDate };
  }

  corrected(saved: boolean): void {
    this.correcting = null;
    if (saved) this.getShifts();
  }

  openPayroll(): void {
    const { startDate, endDate, locationId } = this.filterForm.value;
    this.payroll = {
      period: 'previous', shape: 'day', from: startDate, to: endDate, ...this.payroll,
      locationId: locationId ? Number(locationId) : null,
    };
    this.payrollOpen = true;
  }

  /** Clock times are fixed in the day itself; a day to approve is shown in the list, where its status is. */
  openPayrollDay({ personId, day, punches }: PayrollDay): void {
    if (punches && this.canCorrect) {
      // The export comes back when the day is closed.
      this.correcting = { personId, day };
      return;
    }
    this.payrollOpen = false;
    this.filterForm.patchValue({ startDate: day, endDate: day, locationId: null, personId });
    this.getShifts();
  }

  usePeriod(period: PayPeriod): void {
    this.filterForm.patchValue({ startDate: period.start, endDate: period.end });
    this.getShifts();
  }

  isPeriod(period: PayPeriod): boolean {
    return this.filterForm.value.startDate === period.start && this.filterForm.value.endDate === period.end;
  }

  /** Days marked "avoid" are not paid, so they are left out. */
  totalsOf(rows: SummaryShift[]): PersonTotals[] {
    const people = new Map<number, PersonTotals>();
    const toReview = new Set<string>();
    for (const s of rows.filter(r => r.status !== 'avoid')) {
      const t = people.get(s.personId) ?? { personId: s.personId, personName: s.personName, regular: 0, overtime: 0, total: 0, toReview: 0 };
      t.regular += s.regularHours;
      t.overtime += s.overtimeHours;
      t.total += s.totalHours;
      people.set(s.personId, t);
      if (s.status !== 'approved' && !toReview.has(this.selectionKey(s))) {
        toReview.add(this.selectionKey(s));
        t.toReview++;
      }
    }
    return [...people.values()].sort((a, b) => a.personName.localeCompare(b.personName));
  }

  toggleView(mode: 'cards' | 'table') {
    this.viewMode = mode;
  }

  exportToCsv() {
    const rows = (this.shiftsList || []).filter(r => !this.exportApprovedOnly || r.status === 'approved');
    if (!rows.length) {
      return;
    }
    const header = ['Day','Person','Location','Area','Start Time','End Time','Break Time (min)','Regular Hours','Overtime Hours','Total Hours','Break Taken Off By Rule','Corrected','To Check'];
    const csvLines = [header.join(',')];
    for (const s of rows) {
      const day = this.formatDate(s.day);
      const start = this.formatTime(s.minStartTime);
      const end = this.formatTime(s.maxEndTime);
      const line = [
        this.escapeCsv(day),
        this.escapeCsv(s.personName ?? ''),
        this.escapeCsv(s.locationName ?? ''),
        this.escapeCsv(s.areaName ?? ''),
        this.escapeCsv(start),
        this.escapeCsv(end),
        String(s.breakTime ?? 0),
        this.round(s.regularHours, 4),
        this.round(s.overtimeHours, 4),
        this.round(s.totalHours, 4),
        s.breakAutoDeducted ? 'yes' : '',
        s.corrected ? 'yes' : '',
        s.issue ?? ''
      ].join(',');
      csvLines.push(line);
    }
    const csvContent = '\uFEFF' + csvLines.join('\n');
    this.downloadCsv(`shift-summaries_${this.shown.startDate}_${this.shown.endDate}.csv`, csvContent);
  }

  private round(hours: number, decimals: number): string {
    return String(Number((hours ?? 0).toFixed(decimals)));
  }

  private downloadCsv(filename: string, content: string) {
    const blob = new Blob([content], { type: 'text/csv;charset=utf-8;' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = filename;
    a.style.display = 'none';
    document.body.appendChild(a);
    a.click();
    document.body.removeChild(a);
    URL.revokeObjectURL(url);
  }

  private formatDate(value: any): string {
    try {
      const d = new Date(value);
      // The day is a calendar date, not an instant: showing it in local time can move it one day back.
      return isNaN(d.getTime()) ? String(value ?? '') : d.toLocaleDateString(undefined, { timeZone: 'UTC' });
    } catch { return String(value ?? ''); }
  }

  private formatTime(value: any): string {
    if (!value) return '';
    try {
      const d = new Date(value);
      return isNaN(d.getTime()) ? String(value ?? '') : d.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }); // clock:csv
    } catch { return String(value ?? ''); }
  }

  private escapeCsv(field: string): string {
    if (field == null) return '';
    // Names are typed by people, and a spreadsheet runs a cell that starts like a formula.
    const f = /^[=+\-@\t\r]/.test(field) ? `'${field}` : String(field);
    return /[",\n]/.test(f) ? '"' + f.replace(/"/g, '""') + '"' : f;
  }

  /** Approval covers the whole day, so one unfinished row blocks every row of that person and day. */
  canApprove(shift: SummaryShift): boolean {
    const key = this.selectionKey(shift);
    return !shift.needsBothSites && shift.ownApproval !== 'another' && !this.shiftsList.some(s => this.selectionKey(s) === key && !!s.issue && s.issue !== 'auto-clock-out');
  }

  /** The clock-out time was invented, so someone has to look at the day before approving it. */
  private hasAutoClockOut(shift: SummaryShift): boolean {
    const key = this.selectionKey(shift);
    return this.shiftsList.some(s => this.selectionKey(s) === key && s.issue === 'auto-clock-out');
  }

  onStatusChange(shift: SummaryShift, status: 'not_shifted'|'shifted'|'approved'|'avoid') {
    if (!this.activeCompany) return;
    this.actionError = null;
    this.ownLeftOut = 0;
    const payload = {
      personId: shift.personId,
      day: shift.day.substring(0, 10),
      status,
    } as const;
    // A day that starts or stops being paid moves the overtime of the rest of its week.
    if (status === 'avoid' || shift.status === 'avoid') this.hoursChanged = true;
    this.saving++;
    this.summaryShiftService.upsertApproval(this.activeCompany.companyId, payload)
      .pipe(finalize(() => {
        if (--this.saving > 0 || !this.hoursChanged) return;
        this.hoursChanged = false;
        this.load();
      }))
      .subscribe({
        next: _ => {
          const key = this.selectionKey(shift);
          this.shiftsList.filter(s => this.selectionKey(s) === key).forEach(s => {
            s.status = status;
            s.changedAfterApproval = false;
            s.approvedWithoutHours = false;
          });
        },
        error: err => {
          this.actionError = err?.error?.code === 'own_hours' ? 'own' : err?.status === 409 ? 'unfinished' : 'failed';
          // A new object makes the status menu go back to the saved value.
          this.shiftsList = this.shiftsList.map(s => s === shift ? { ...s } : s);
          this.shifts$ = of(this.shiftsList);
        }
      });
  }

  // Selection helpers
  private selectionKey(s: SummaryShift): string {
    const d = new Date(s.day);
    const yyyy = d.getUTCFullYear();
    const mm = String(d.getUTCMonth() + 1).padStart(2, '0');
    const dd = String(d.getUTCDate()).padStart(2, '0');
    return `${s.personId}-${yyyy}-${mm}-${dd}`;
  }

  isSelected(s: SummaryShift): boolean {
    return this.selectedKeys.has(this.selectionKey(s));
  }

  get allSelected(): boolean {
    const rows = this.shiftsList || [];
    return rows.length > 0 && rows.every(s => this.isSelected(s));
  }

  toggleSelection(s: SummaryShift, checked: boolean) {
    const key = this.selectionKey(s);
    if (checked) this.selectedKeys.add(key); else this.selectedKeys.delete(key);
  }

  toggleSelectAll(checked: boolean) {
    if (checked) {
      (this.shiftsList || []).forEach(s => this.selectedKeys.add(this.selectionKey(s)));
    } else {
      this.selectedKeys.clear();
    }
  }

  applyBulk() {
    if (!this.activeCompany) return;
    const status = this.bulkStatus;
    const map = new Map(this.shiftsList.map(s => [this.selectionKey(s), s] as const));
    const keys = Array.from(this.selectedKeys);
    const leftOut = status !== 'approved' ? 0 : new Set(this.shiftsList
      .filter(s => s.ownApproval === 'another' && (s.status !== 'approved' || s.changedAfterApproval))
      .map(s => this.selectionKey(s)).filter(k => this.selectedKeys.has(k))).size;
    keys.forEach(k => {
      const s = map.get(k);
      if (s && !s.needsBothSites && (status !== 'approved' || (this.canApprove(s) && !this.hasAutoClockOut(s)))) this.onStatusChange(s, status);
    });
    this.ownLeftOut = leftOut;
  }

  statusLabel(status?: string): string {
    switch (status) {
      case 'approved': return $localize`:@@status.approved:Approved`;
      case 'avoid': return $localize`:@@shift_summaries.status_avoid:Avoid`;
      case 'not_shifted': return $localize`:@@shift_summaries.status_not_shifted:Not Shifted`;
      case 'shifted':
      default: return $localize`:@@shift_summaries.status_shifted:Shifted`;
    }
  }

  statusClass(status?: string): string {
    switch (status) {
      case 'approved': return 'status-badge status-approved';
      case 'avoid': return 'status-badge status-avoid';
      case 'not_shifted': return 'status-badge status-not-shifted';
      case 'shifted':
      default: return 'status-badge status-shifted';
    }
  }
}
