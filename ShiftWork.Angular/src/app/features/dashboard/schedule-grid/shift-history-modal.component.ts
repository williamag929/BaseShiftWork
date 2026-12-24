import { Component, Input, Output, EventEmitter, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ShiftEventService } from 'src/app/core/services/shift-event.service';
import { ScheduleService } from 'src/app/core/services/schedule.service';
import { PermissionService } from 'src/app/core/services/permission.service';
import { DayCorrectionComponent } from '../shiftsummaries/day-correction.component';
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

import { StatusLabelPipe } from 'src/app/shared/pipes/status-label.pipe';

@Component({
  selector: 'app-shift-history-modal',
  standalone: true,
  imports: [CommonModule, FormsModule, DayCorrectionComponent, StatusLabelPipe],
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
  /** yyyy-MM-dd of the day being corrected. */
  correctingDay: string | null = null;
  planned: { start: string; end: string; locationId: number | null } | null = null;

  constructor(
    private shiftEventService: ShiftEventService,
    private scheduleService: ScheduleService,
    private permissions: PermissionService
  ) {}

  ngOnInit(): void {
    this.loadHistory();
  }

  loadHistory(): void {
    if (!this.personId || !this.companyId) {
      this.errorMessage = $localize`:@@history.no_person:Choose an employee first.`;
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
      this.errorMessage = $localize`:@@history.load_failed:The history couldn't be loaded. Try again.`;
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
      case 'completed': return $localize`:@@status.completed:Completed`;
      case 'missed': return $localize`:@@status.missed:Missed`;
      case 'partial': return $localize`:@@shift_history.in_progress:In progress`;
      case 'sick': return $localize`:@@shift_history.sick:Sick`;
      case 'timeoff': return $localize`:@@schedule_grid.avail_timeoff:Time off`;
      default: return $localize`:@@active_sites.unknown:Unknown`;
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

  get canCorrect(): boolean {
    return this.permissions.hasPermission('shift-events.update');
  }

  correct(entry: ShiftHistoryEntry): void {
    const missed = entry.status === 'missed' ? entry.schedules[0] : undefined;
    // Planned times are wall-clock digits written as UTC.
    const digits = (at: Date | string) => new Date(at).toISOString().substring(11, 16);
    this.planned = missed ? { start: digits(missed.startDate), end: digits(missed.endDate), locationId: missed.locationId ?? null } : null;
    this.correctingDay = entry.date.toLocaleDateString('en-CA');
  }

  corrected(saved: boolean): void {
    this.correctingDay = null;
    if (saved) this.loadHistory();
  }

  canApproveMissed(entry: ShiftHistoryEntry): boolean {
    return this.canCorrect && entry.status === 'missed' && entry.schedules.length > 0;
  }

  punchType(event: ShiftEvent): string {
    return (event.eventType || '').replace('_', '').toLowerCase();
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
        this.actionError = $localize`:@@schedule.save_failed:The schedule wasn't saved. Try again.`;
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
        this.actionError = $localize`:@@history.approve_failed:The shift wasn't approved. Try again.`;
      }
    });
  }

  isUnpublished(schedule: Schedule): boolean {
    return (schedule.status || '').toLowerCase() !== 'published';
  }
}
