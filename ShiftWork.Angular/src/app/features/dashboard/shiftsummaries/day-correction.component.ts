import { DayTimePipe, WallTimesPipe } from 'src/app/shared/times';
import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import { AfterViewInit, Component, ElementRef, EventEmitter, Input, OnInit, Output, ViewChild, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { MatIconModule } from '@angular/material/icon';
import { Subscription, firstValueFrom } from 'rxjs';
import { LocationService } from 'src/app/core/services/location.service';
import { PeopleService } from 'src/app/core/services/people.service';
import { PermissionService } from 'src/app/core/services/permission.service';
import { SummaryShiftService } from 'src/app/core/services/summary-shift.service';
import { TimesheetDay, TimesheetDayService, TimesheetShift } from 'src/app/core/services/timesheet-day.service';
import { Location } from 'src/app/core/models/location.model';
import { People } from 'src/app/core/models/people.model';
import { LzButtonDirective } from 'src/app/shared/ui/button/lz-button.directive';

/** Corrects the clock times of one person's day. Without a person it asks for one first. */
@Component({
  selector: 'app-day-correction',
  standalone: true,
  imports: [DayTimePipe, WallTimesPipe, CommonModule, FormsModule, MatIconModule, LzButtonDirective],
  templateUrl: './day-correction.component.html',
  // The build drops Tailwind's backdrop: colour when it has transparency.
  styles: 'dialog::backdrop { background: color-mix(in srgb, var(--lz-ink) 50%, transparent); }'
})
export class DayCorrectionComponent implements OnInit, AfterViewInit {
  private readonly confirms = inject(ConfirmService);
  @Input({ required: true }) companyId = '';
  @Input() personId: number | null = null;
  /** yyyy-MM-dd */
  @Input({ required: true }) day = '';
  /** What the day should have had, offered when nothing was clocked. */
  @Input() planned: { start: string; end: string; locationId: number | null } | null = null;
  /** True when something was saved. */
  @Output() closed = new EventEmitter<boolean>();
  @ViewChild('dialog') dialog!: ElementRef<HTMLDialogElement>;

  readonly today = new Date().toLocaleDateString('en-CA');
  choosing = false;
  people: People[] = [];
  sites: Location[] = [];
  data: TimesheetDay | null = null;
  shifts: TimesheetShift[] = [];
  reason = '';
  busy = false;
  problem = '';
  private original = '';
  private asked: { code: string; approve: boolean; times: string } | null = null;
  private saved = false;
  private loading?: Subscription;

  constructor(
    private days: TimesheetDayService,
    private approvals: SummaryShiftService,
    private locations: LocationService,
    private peopleService: PeopleService,
    private permissions: PermissionService
  ) {}

  ngOnInit(): void {
    this.choosing = this.personId == null;
    this.locations.getLocations(this.companyId).subscribe({ next: l => this.sites = l ?? [], error: () => this.sites = [] });
    if (this.choosing) this.peopleService.getPeople(this.companyId, 1, 1000).subscribe({ next: p => this.people = p ?? [], error: () => this.fail('load') });
    this.load();
  }

  ngAfterViewInit(): void {
    this.dialog.nativeElement.showModal();
  }

  load(): void {
    this.loading?.unsubscribe();
    this.data = null;
    this.problem = '';
    this.asked = null;
    if (this.personId == null || !this.day) return;
    this.loading = this.days.get(this.companyId, this.personId, this.day).subscribe({ next: d => this.show(d), error: () => this.fail('load') });
  }

  /** Hours the server would only save after a yes, while they are still the ones it asked about. */
  get doubt(): { code: string; approve: boolean } | null {
    return this.asked?.times === JSON.stringify(this.shifts) ? this.asked : null;
  }

  private get approves(): boolean {
    return this.permissions.hasPermission('shift-summary-approvals.update');
  }

  get canApprove(): boolean {
    return this.approves && this.data?.ownApproval !== 'another';
  }

  /** Why your own day can't be approved by you, or what the record will say when you do. */
  get ownHours(): 'another' | 'self' | null {
    return this.approves ? this.data?.ownApproval ?? null : null;
  }

  /** The photo shown larger. */
  large: { url: string; alt: string } | null = null;
  readonly brokenPhotos = new Set<string>();
  @ViewChild('photoDialog') photoDialog!: ElementRef<HTMLDialogElement>;

  hasPhoto(s: { photos?: { photoUrl: string | null }[] | null }): boolean {
    return !!s.photos?.some(p => !!p.photoUrl);
  }

  photoAlt(punch: 'clockin' | 'clockout'): string {
    const name = this.data?.personName ?? '';
    return punch === 'clockin'
      ? $localize`:@@day_correction.photo_in:Photo at clock-in, ${name}:name:`
      : $localize`:@@day_correction.photo_out:Photo at clock-out, ${name}:name:`;
  }

  enlarge(url: string, punch: 'clockin' | 'clockout'): void {
    this.large = { url, alt: this.photoAlt(punch) };
    this.photoDialog.nativeElement.showModal();
  }

  get complete(): boolean {
    return this.shifts.length > 0 && this.shifts.every(s => !!s.start && !!s.end);
  }

  get ready(): boolean {
    return !this.busy && !!this.data && this.reason.trim().length >= 3 && this.edited;
  }

  private get edited(): boolean {
    return JSON.stringify(this.shifts) !== this.original;
  }

  add(): void {
    this.shifts.push({ clockInId: null, clockOutId: null, locationId: this.shifts[0]?.locationId ?? (this.sites.length === 1 ? this.sites[0].locationId : null), start: '', end: '', breakMinutes: null });
  }

  remove(index: number): void {
    this.shifts.splice(index, 1);
    this.timesChanged();
  }

  /** With other times the company's rule may take another break, so the one shown is not kept or counted. */
  timesChanged(): void {
    const loaded: TimesheetShift[] = this.data?.shifts ?? [];
    const same = (a: TimesheetShift) => loaded.find(b => a.clockInId === b.clockInId && a.clockOutId === b.clockOutId);
    const changed = this.shifts.length !== loaded.length || this.shifts.some(s => {
      const was = same(s);
      return !was || (s.start || null) !== was.start || (s.end || null) !== was.end;
    });
    for (const s of this.shifts.filter(s => s.breakByRule && !s.breakTyped)) {
      const was = same(s)!.breakMinutes;
      if (changed && s.breakMinutes === was) s.breakMinutes = null;
      else if (!changed && s.breakMinutes === null) s.breakMinutes = was;
    }
  }

  typedBreak(s: TimesheetShift): void {
    s.breakTyped = s.breakMinutes !== null;
  }

  /** Minutes are whole: the server refuses a fraction, and pay comes out of them. */
  wholeBreak(s: TimesheetShift): void {
    if (s.breakMinutes !== null) s.breakMinutes = Math.max(0, Math.round(s.breakMinutes));
  }

  /** Hours of a row while it is being edited; null until both times are there. */
  hours(s: TimesheetShift): number | null {
    if (!s.start || !s.end) return null;
    const minutes = (t: string) => Number(t.slice(0, 2)) * 60 + Number(t.slice(3, 5));
    const elapsed = minutes(s.end) - minutes(s.start);
    return Math.max(0, elapsed + (elapsed <= 0 ? 1440 : 0) - (s.breakMinutes ?? 0)) / 60;
  }

  readonly abs = Math.abs;

  endsNextDay(s: TimesheetShift): boolean {
    return !!s.start && !!s.end && s.end <= s.start;
  }

  async save(approve: boolean, confirmed = false): Promise<void> {
    if (!this.ready || !this.data || this.personId == null) return;
    this.shifts.forEach(s => this.wholeBreak(s));
    this.busy = true;
    this.problem = '';
    this.asked = null;
    try {
      this.show(await firstValueFrom(this.days.correct(this.companyId, this.personId, this.day, this.data.version, this.reason.trim(), this.shifts, confirmed)));
      this.saved = true;
      this.reason = '';
    } catch (e: any) {
      this.busy = false;
      const code = e?.error?.code ?? 'save';
      if (code === 'long' || code === 'overnight') this.asked = { code, approve, times: JSON.stringify(this.shifts) };
      else this.fail(code);
      return;
    }
    try {
      if (approve) await firstValueFrom(this.approvals.upsertApproval(this.companyId, { personId: this.personId, day: this.day, status: 'approved' }));
      this.close();
    } catch (e: any) {
      this.fail(e?.error?.code === 'own_hours' ? 'own' : 'approve');
    } finally {
      this.busy = false;
    }
  }

  close(event?: Event): void {
    event?.preventDefault();
    if (event && this.busy) return;
    if (event && this.edited) {
      this.confirms.ask({
        message: $localize`:@@day_correction.discard:Close without saving the changes?`,
        confirm: $localize`:@@day_correction.discard_yes:Discard changes`,
        cancel: $localize`:@@day_correction.keep_editing:Keep editing`,
        danger: true,
      }).subscribe((yes) => {
        if (yes) this.close();
      });
      return;
    }
    this.dialog.nativeElement.close();
    this.closed.emit(this.saved);
  }

  private show(day: TimesheetDay): void {
    this.asked = null;
    this.data = day;
    this.shifts = day.shifts.map(s => ({ ...s }));
    if (!this.shifts.length && !this.saved) this.add();
    this.original = JSON.stringify(this.shifts);
    if (!day.shifts.length && !this.saved && this.planned) Object.assign(this.shifts[0], this.planned);
  }

  private fail(code: string): void {
    this.problem = {
      load: $localize`:@@day_correction.error_load:The day couldn't be loaded. Close this and try again.`,
      changed: $localize`:@@day_correction.error_changed:Someone changed this day while you were editing. Close this, open it again and check the times.`,
      times: $localize`:@@day_correction.error_times:Enter the clock-in and the clock-out. To take a shift out, use Remove.`,
      future: $localize`:@@day_correction.error_future:A time is in the future.`,
      overlap: $localize`:@@day_correction.error_overlap:Two shifts overlap. Check this day, the one before and the one after.`,
      break: $localize`:@@day_correction.error_break:The break is longer than the shift.`,
      location: $localize`:@@day_correction.error_location:Choose the job site of each shift.`,
      reason: $localize`:@@day_correction.error_reason:Write why you are changing the times.`,
      nothing: $localize`:@@day_correction.error_nothing:There is nothing to change.`,
      own: $localize`:@@own_hours.refused:Someone else has to approve your own hours.`,
      approve: $localize`:@@day_correction.error_approve:The times were saved, but the day wasn't approved. Approve it from the list.`,
    }[code] ?? $localize`:@@day_correction.error_save:The times weren't saved. Try again.`;
  }
}
