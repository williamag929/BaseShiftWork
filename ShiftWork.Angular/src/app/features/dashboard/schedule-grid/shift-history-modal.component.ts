import { Component, Input, Output, EventEmitter, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { ShiftEventService } from 'src/app/core/services/shift-event.service';
import { ScheduleService } from 'src/app/core/services/schedule.service';
import { LocationService } from 'src/app/core/services/location.service';
import { wallDigitsToInstant } from 'src/app/core/utils/wall-time';
import { ShiftEvent } from 'src/app/core/models/shift-event.model';
import { Schedule } from 'src/app/core/models/schedule.model';

interface ShiftHistoryEntry {
  date: Date;
  schedules: Schedule[];
  events: ShiftEvent[];
  clockIn?: Date;
  clockOut?: Date;
  duration?: string;
  status: 'completed' | 'missed' | 'partial' | 'sick' | 'timeoff';
}

@Component({
  selector: 'app-shift-history-modal',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './shift-history-modal.component.html',
  styleUrl: './shift-history-modal.component.css'
})
export class ShiftHistoryModalComponent implements OnInit {
  @Input() personId: number | null = null;
  @Input() personName: string = '';
  @Input() companyId: string = '';
  @Output() close = new EventEmitter<void>();

  loading: boolean = true;
  historyEntries: ShiftHistoryEntry[] = [];
  errorMessage: string = '';
  actionError: string = '';
  
  // Filter options
  dateRange: 'week' | 'month' | 'quarter' | 'year' | 'all' = 'month';
  statusFilter: 'all' | 'completed' | 'missed' | 'sick' = 'all';

  editingScheduleId: number | null = null;
  editStartTime: string = '';
  editEndTime: string = '';
  editingClockEntryKey: string | null = null;
  editClockInTime: string = '';
  editClockOutTime: string = '';

  constructor(
    private shiftEventService: ShiftEventService,
    private scheduleService: ScheduleService,
    private locationService: LocationService
  ) {}

  ngOnInit(): void {
    this.loadHistory();
  }

  loadHistory(): void {
    if (!this.personId || !this.companyId) {
      this.errorMessage = 'Missing person or company information';
      this.loading = false;
      return;
    }

    this.loading = true;
    this.errorMessage = '';
    this.actionError = '';

    // Calculate date range
    const endDate = new Date();
    const startDate = new Date();
    switch (this.dateRange) {
      case 'week':
        startDate.setDate(endDate.getDate() - 7);
        break;
      case 'month':
        startDate.setMonth(endDate.getMonth() - 1);
        break;
      case 'quarter':
        startDate.setMonth(endDate.getMonth() - 3);
        break;
      case 'year':
        startDate.setFullYear(endDate.getFullYear() - 1);
        break;
      case 'all':
        startDate.setFullYear(endDate.getFullYear() - 2); // Last 2 years
        break;
    }

    // Fetch both schedules and events
    Promise.all([
      this.scheduleService.getSchedules(this.companyId).toPromise(),
      this.shiftEventService.getShiftEventsByPersonId(this.companyId, this.personId).toPromise()
    ]).then(([schedules, events]) => {
      // Filter by person and date range
      const personSchedules = (schedules || []).filter(s => 
        s.personId === this.personId &&
        new Date(s.startDate) >= startDate &&
        new Date(s.startDate) <= endDate
      );

      const personEvents = (events || []).filter(e =>
        new Date(e.eventDate) >= startDate &&
        new Date(e.eventDate) <= endDate
      );

      // Group by date
      this.historyEntries = this.groupHistoryByDate(personSchedules, personEvents);
      this.loading = false;
    }).catch(err => {
      console.error('Failed to load shift history', err);
      this.errorMessage = 'Failed to load shift history. Please try again.';
      this.loading = false;
    });
  }

  groupHistoryByDate(schedules: Schedule[], events: ShiftEvent[]): ShiftHistoryEntry[] {
    const dateMap = new Map<string, ShiftHistoryEntry>();

    // A schedule's day is its UTC digits (wall clock); an event's day is local. Both land on the same key.
    const entryFor = (year: number, month: number, day: number): ShiftHistoryEntry => {
      const dateKey = `${year}-${month}-${day}`;
      if (!dateMap.has(dateKey)) {
        dateMap.set(dateKey, { date: new Date(year, month, day), schedules: [], events: [], status: 'completed' });
      }
      return dateMap.get(dateKey)!;
    };

    schedules.forEach(schedule => {
      const d = new Date(schedule.startDate);
      entryFor(d.getUTCFullYear(), d.getUTCMonth(), d.getUTCDate()).schedules.push(schedule);
    });

    const maxShiftMs = 24 * 60 * 60 * 1000;
    let openEntry: { entry: ShiftHistoryEntry; since: number } | null = null;
    const ordered = [...events].sort((a, b) => new Date(a.eventDate).getTime() - new Date(b.eventDate).getTime());
    for (const event of ordered) {
      const at = new Date(event.eventDate);
      const type = this.punchType(event);
      let entry = entryFor(at.getFullYear(), at.getMonth(), at.getDate());

      if (type === 'clockin') {
        entry.clockIn = at;
        entry.clockOut = undefined;
        openEntry = { entry, since: at.getTime() };
      } else if (type === 'clockout') {
        // A night shift ends the next day but belongs to the day it started.
        if (openEntry && at.getTime() - openEntry.since <= maxShiftMs) entry = openEntry.entry;
        entry.clockOut = at;
        openEntry = null;
      } else if (type === 'sick' || type === 'timeoff') {
        entry.status = type;
      }
      entry.events.push(event);
    }
    dateMap.forEach((entry, key) => {
      if (entry.schedules.length === 0 && entry.events.length === 0) dateMap.delete(key);
    });

    // Calculate durations and determine status
    dateMap.forEach((entry, key) => {
      if (entry.clockIn && entry.clockOut) {
        const diff = entry.clockOut.getTime() - entry.clockIn.getTime();
        const hours = Math.floor(diff / (1000 * 60 * 60));
        const minutes = Math.floor((diff % (1000 * 60 * 60)) / (1000 * 60));
        entry.duration = `${hours}h ${minutes}m`;
        entry.status = 'completed';
      } else if (entry.schedules.length > 0 && !entry.clockIn && entry.status === 'completed') {
        if (entry.clockOut) {
          entry.status = 'partial';
          return;
        }
        // Had a schedule but no clock-in
        const scheduleDate = new Date(entry.schedules[0].startDate);
        if (scheduleDate < new Date()) {
          entry.status = 'missed';
        }
      } else if (!!entry.clockIn !== !!entry.clockOut) {
        entry.status = 'partial';
      }
    });

    // Convert to array and sort by date (newest first)
    return Array.from(dateMap.values())
      .sort((a, b) => b.date.getTime() - a.date.getTime());
  }

  get filteredEntries(): ShiftHistoryEntry[] {
    if (this.statusFilter === 'all') {
      return this.historyEntries;
    }
    return this.historyEntries.filter(e => e.status === this.statusFilter);
  }

  onDateRangeChange(): void {
    this.loadHistory();
  }

  onClose(): void {
    this.close.emit();
  }

  formatTime(date: Date | undefined): string {
    if (!date) return '--:--';
    const hours = date.getHours().toString().padStart(2, '0');
    const minutes = date.getMinutes().toString().padStart(2, '0');
    return `${hours}:${minutes}`;
  }

  getStatusColor(status: string): string {
    switch (status) {
      case 'completed': return 'var(--lz-success)';
      case 'missed': return 'var(--lz-danger)';
      case 'partial': return 'var(--lz-draft-border)';
      case 'sick': return 'var(--lz-amber-ink)';
      case 'timeoff': return 'var(--lz-info-ink)';
      default: return 'var(--lz-ink-soft)';
    }
  }

  getStatusLabel(status: string): string {
    switch (status) {
      case 'completed': return 'Completed';
      case 'missed': return 'Missed';
      case 'partial': return 'In Progress';
      case 'sick': return 'Sick';
      case 'timeoff': return 'Time Off';
      default: return 'Unknown';
    }
  }

  getStatusIcon(status: string): string {
    switch (status) {
      case 'completed': return 'bi-check-circle-fill';
      case 'missed': return 'bi-x-circle-fill';
      case 'partial': return 'bi-clock-fill';
      case 'sick': return 'bi-thermometer-half';
      case 'timeoff': return 'bi-calendar-x';
      default: return 'bi-question-circle';
    }
  }

  getCompletedCount(): number {
    return this.filteredEntries.filter(e => e.status === 'completed').length;
  }

  getMissedCount(): number {
    return this.filteredEntries.filter(e => e.status === 'missed').length;
  }

  canManualClockOut(entry: ShiftHistoryEntry): boolean {
    return !!entry.clockIn && !entry.clockOut;
  }

  canApproveMissed(entry: ShiftHistoryEntry): boolean {
    return entry.status === 'missed' && entry.schedules.length > 0;
  }

  startEditClockTimes(entry: ShiftHistoryEntry): void {
    this.editingClockEntryKey = this.getEntryKey(entry);
    this.editClockInTime = entry.clockIn ? this.toTimeInput(entry.clockIn) : '';
    this.editClockOutTime = entry.clockOut ? this.toTimeInput(entry.clockOut) : '';
    this.actionError = '';
  }

  cancelEditClockTimes(): void {
    this.editingClockEntryKey = null;
    this.editClockInTime = '';
    this.editClockOutTime = '';
  }

  /** Adds or corrects the last clock-in and clock-out of the day, then reloads what the server saved. */
  async saveClockTimes(entry: ShiftHistoryEntry): Promise<void> {
    if (!this.companyId || !this.personId) return;

    const clockInEvent = this.getLatestEvent(entry, 'clockin');
    // With a second shift still open, the last clock-out belongs to the first one: leave it alone.
    const clockOutEvent = entry.clockOut ? this.getLatestEvent(entry, 'clockout') : undefined;
    const clockIn = this.editClockInTime ? this.roundToFiveMinutes(this.buildDateWithTime(entry.date, this.editClockInTime)) : null;
    let clockOut = this.editClockOutTime ? this.roundToFiveMinutes(this.buildDateWithTime(entry.date, this.editClockOutTime)) : null;
    // 22:00 to 06:00: the clock-out is on the next day.
    if (clockIn && clockOut && clockOut <= clockIn) clockOut = this.buildDateWithTime(this.nextDay(entry.date), this.editClockOutTime);

    this.actionError = '';
    try {
      if (clockIn && this.timeChanged(entry.clockIn, this.editClockInTime)) {
        await this.savePunch('clockin', clockIn, clockInEvent);
      }
      if (clockOut && (!entry.clockOut || clockOut.toDateString() !== entry.clockOut.toDateString() || this.timeChanged(entry.clockOut, this.editClockOutTime))) {
        await this.savePunch('clockout', clockOut, clockOutEvent);
      }
      this.cancelEditClockTimes();
      this.loadHistory();
    } catch (err) {
      console.error('Failed to save clock times', err);
      this.loadHistory();
      this.actionError = $localize`:@@shift_history.save_failed:Some times weren't saved. Check them and try again.`;
    }
  }

  async deletePunch(event: ShiftEvent): Promise<void> {
    if (!window.confirm($localize`:@@shift_history.delete_confirm:Delete this punch? You can't undo this.`)) return;
    try {
      await firstValueFrom(this.shiftEventService.deleteShiftEvent(this.companyId, event.eventLogId), { defaultValue: undefined });
      this.cancelEditClockTimes();
      this.loadHistory();
    } catch (err) {
      console.error('Failed to delete punch', err);
      this.actionError = $localize`:@@shift_history.delete_failed:The punch wasn't deleted. Try again.`;
    }
  }

  punches(entry: ShiftHistoryEntry): ShiftEvent[] {
    return entry.events.filter(e => ['clockin', 'clockout'].includes(this.punchType(e)));
  }

  punchType(event: ShiftEvent): string {
    return (event.eventType || '').replace('_', '').toLowerCase();
  }

  private timeChanged(current: Date | undefined, typed: string): boolean {
    return !current || this.toTimeInput(current) !== typed;
  }

  private nextDay(date: Date): Date {
    return new Date(date.getFullYear(), date.getMonth(), date.getDate() + 1);
  }

  private savePunch(type: 'clockin' | 'clockout', at: Date, existing?: ShiftEvent, extra: object = {}, description?: string): Promise<ShiftEvent> {
    // Replaces an "automatic clock-out" mark too: a person has now set the time.
    const eventObject = JSON.stringify({ [type === 'clockin' ? 'manualClockIn' : 'manualClockOut']: true, ...this.siteOf(existing), ...extra });
    if (existing) {
      const payload = { ...existing, eventDate: at, eventObject } as ShiftEvent;
      return firstValueFrom(this.shiftEventService.updateShiftEvent(this.companyId, existing.eventLogId, payload));
    }
    const payload = {
      eventLogId: '00000000-0000-0000-0000-000000000000',
      eventDate: at,
      eventType: type,
      companyId: this.companyId,
      personId: this.personId,
      eventObject,
      description: description ?? (type === 'clockin' ? 'Manual clock-in' : 'Manual clock-out'),
      kioskDevice: null,
      geoLocation: null,
      photoUrl: null
    } as ShiftEvent;
    return firstValueFrom(this.shiftEventService.createShiftEvent(this.companyId, payload));
  }

  /** Older punches keep their site only inside eventObject. */
  private siteOf(event?: ShiftEvent): { locationId?: number } {
    try {
      const data = JSON.parse(event?.eventObject || '{}');
      const id = Number(data?.locationId ?? data?.LocationId);
      return id > 0 ? { locationId: id } : {};
    } catch {
      return {};
    }
  }

  async approveMissedShift(entry: ShiftHistoryEntry): Promise<void> {
    if (!this.companyId || !this.personId) return;
    const schedule = entry.schedules[0];
    if (!schedule) return;

    this.actionError = '';
    try {
      const locations = await firstValueFrom(this.locationService.getLocations(this.companyId));
      const zone = locations.find(l => l.locationId === schedule.locationId)?.timezone;
      const site = { approvedMissed: true, locationId: schedule.locationId };
      await this.savePunch('clockin', wallDigitsToInstant(new Date(schedule.startDate), zone), undefined, site, 'Manual clock-in (approved missed shift)');
      await this.savePunch('clockout', wallDigitsToInstant(new Date(schedule.endDate), zone), undefined, site, 'Manual clock-out (approved missed shift)');
      this.loadHistory();
    } catch (err) {
      console.error('Failed to approve missed shift', err);
      this.loadHistory();
      this.actionError = $localize`:@@shift_history.save_failed:Some times weren't saved. Check them and try again.`;
    }
  }

  startEditSchedule(schedule: Schedule): void {
    this.editingScheduleId = schedule.scheduleId;
    const sd = new Date(schedule.startDate);
    const ed = new Date(schedule.endDate);
    this.editStartTime = sd.getUTCHours().toString().padStart(2, '0') + ':' + sd.getUTCMinutes().toString().padStart(2, '0');
    this.editEndTime = ed.getUTCHours().toString().padStart(2, '0') + ':' + ed.getUTCMinutes().toString().padStart(2, '0');
    this.actionError = '';
  }

  cancelEditSchedule(): void {
    this.editingScheduleId = null;
    this.editStartTime = '';
    this.editEndTime = '';
  }

  saveScheduleTime(schedule: Schedule): void {
    if (!this.companyId) return;
    const origStart = new Date(schedule.startDate);
    const origEnd = new Date(schedule.endDate);
    const [sh, sm] = this.editStartTime.split(':').map(Number);
    const [eh, em] = this.editEndTime.split(':').map(Number);
    const startDate = new Date(Date.UTC(origStart.getUTCFullYear(), origStart.getUTCMonth(), origStart.getUTCDate(), sh, sm, 0));
    const endDate = new Date(Date.UTC(origEnd.getUTCFullYear(), origEnd.getUTCMonth(), origEnd.getUTCDate(), eh, em, 0));

    const updated: Schedule = {
      ...schedule,
      startDate,
      endDate
    } as Schedule;

    this.scheduleService.updateSchedule(this.companyId, schedule.scheduleId, updated).subscribe({
      next: () => {
        schedule.startDate = startDate;
        schedule.endDate = endDate;
        this.cancelEditSchedule();
      },
      error: (err) => {
        console.error('Failed to update schedule time', err);
        this.actionError = 'Failed to update schedule time.';
      }
    });
  }

  approveSchedule(schedule: Schedule): void {
    if (!this.companyId) return;
    const updated: Schedule = {
      ...schedule,
      status: 'published'
    } as Schedule;

    this.scheduleService.updateSchedule(this.companyId, schedule.scheduleId, updated).subscribe({
      next: () => {
        schedule.status = 'published';
      },
      error: (err) => {
        console.error('Failed to approve schedule', err);
        this.actionError = 'Failed to approve schedule.';
      }
    });
  }

  manualClockOut(entry: ShiftHistoryEntry): void {
    this.startEditClockTimes(entry);
    if (!this.editClockOutTime) {
      this.editClockOutTime = this.toTimeInput(new Date());
    }
  }

  isUnpublished(schedule: Schedule): boolean {
    return (schedule.status || '').toLowerCase() !== 'published';
  }

  private toTimeInput(date: Date): string {
    const hours = date.getHours().toString().padStart(2, '0');
    const minutes = date.getMinutes().toString().padStart(2, '0');
    return `${hours}:${minutes}`;
  }

  private buildDateWithTime(date: Date, time: string): Date {
    const [h, m] = time.split(':').map(Number);
    const copy = new Date(date);
    copy.setHours(h, m, 0, 0);
    return copy;
  }

  private roundToFiveMinutes(date: Date): Date {
    const rounded = new Date(date);
    const minutes = rounded.getMinutes();
    const roundedMinutes = Math.round(minutes / 5) * 5;
    if (roundedMinutes === 60) {
      rounded.setHours(rounded.getHours() + 1, 0, 0, 0);
    } else {
      rounded.setMinutes(roundedMinutes, 0, 0);
    }
    return rounded;
  }

  private getEntryKey(entry: ShiftHistoryEntry): string {
    return entry.date.toDateString();
  }

  private getLatestEvent(entry: ShiftHistoryEntry, type: string): ShiftEvent | undefined {
    return entry.events
      .filter(e => this.punchType(e) === type)
      .sort((a, b) => new Date(b.eventDate).getTime() - new Date(a.eventDate).getTime())[0];
  }
}
