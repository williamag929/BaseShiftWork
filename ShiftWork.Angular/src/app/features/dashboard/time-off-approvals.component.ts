import { WallTimesPipe, dayTime } from 'src/app/shared/times';
import { serverProblem } from 'src/app/shared/server-problem';
import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import { requestDay } from 'src/app/core/utils/request-day';
import { Component, Inject, LOCALE_ID, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { MatSnackBar, MatSnackBarModule } from '@angular/material/snack-bar';
import { Store } from '@ngrx/store';
import { Observable } from 'rxjs';
import { AppState } from 'src/app/store/app.state';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { TimeOffRequestService } from 'src/app/core/services/time-off-request.service';
import { PeopleService } from 'src/app/core/services/people.service';
import { PtoService } from 'src/app/core/services/pto.service';
import { People } from 'src/app/core/models/people.model';
import { TimeOffRequest } from 'src/app/core/models/time-off-request.model';

import { StatusLabelPipe } from 'src/app/shared/pipes/status-label.pipe';

@Component({
  selector: 'app-time-off-approvals',
  standalone: true,
  imports: [WallTimesPipe, CommonModule, FormsModule, MatSnackBarModule, StatusLabelPipe],
  templateUrl: './time-off-approvals.component.html',
  styleUrls: ['./time-off-approvals.component.css']
})
export class TimeOffApprovalsComponent implements OnInit {
  private readonly confirms = inject(ConfirmService);
  activeCompany$: Observable<any>;
  activeCompany: any;

  loading = false;
  error: string | null = null;
  requests: TimeOffRequest[] = [];
  people: People[] = [];
  ptoBalances: { [personId: number]: number } = {}; // cache PTO balances

  // Filters
  search: string = '';
  startDate?: string;
  endDate?: string;
  status: 'Pending' | 'Approved' | 'Denied' | 'All' = 'Pending';
  personId?: number;

  // Paging
  page = 1;
  pageSize = 10;

  // Inline notes
  noteText: { [id: number]: string } = {};

  constructor(
    private store: Store<AppState>,
    private timeOffService: TimeOffRequestService,
    private peopleService: PeopleService,
    private ptoService: PtoService,
    private snackBar: MatSnackBar,
    @Inject(LOCALE_ID) private locale: string
  ) {
    this.activeCompany$ = this.store.select(selectActiveCompany);
  }

  ngOnInit(): void {
    this.activeCompany$.subscribe(company => {
      if (company) {
        this.activeCompany = company;
        this.loadPeople();
        this.loadRequests();
      }
    });
  }

  get pagedRequests(): TimeOffRequest[] {
    const start = (this.page - 1) * this.pageSize;
    return this.requests.slice(start, start + this.pageSize);
  }

  get totalPages(): number {
    return Math.max(1, Math.ceil(this.requests.length / this.pageSize));
  }

  nextPage(): void { if (this.page < this.totalPages) this.page++; }
  prevPage(): void { if (this.page > 1) this.page--; }

  loadPeople(): void {
    if (!this.activeCompany?.companyId) return;
    this.peopleService.getPeople(this.activeCompany.companyId).subscribe({
      next: (list) => this.people = list,
      error: () => {}
    });
  }

  loadRequests(): void {
    if (!this.activeCompany?.companyId) return;
    this.loading = true;
    this.error = null;

    const start = this.startDate ? new Date(this.startDate) : undefined;
    const end = this.endDate ? new Date(this.endDate) : undefined;
    const statusFilter = this.status === 'All' ? undefined : this.status;

    this.timeOffService
      .getTimeOffRequests(this.activeCompany.companyId, this.personId, statusFilter, start, end)
      .subscribe({
        next: (list) => {
          // Optional client-side search by person name or reason
          const q = this.search.trim().toLowerCase();
          this.requests = q
            ? list.filter(r => (r.personName || '').toLowerCase().includes(q) || (r.reason || '').toLowerCase().includes(q))
            : list;
          this.loading = false;
          this.page = 1; // reset paging on reload
          // Load PTO balances for all persons with pending PTO/Vacation requests
          this.loadPtoBalances();
        },
        error: (err) => {
          console.error('Failed to load time-off requests', err);
          this.error = $localize`:@@time_off_approvals.load_failed:Failed to load time-off requests`;
          this.loading = false;
        }
      });
  }

  clearFilters(): void {
    this.search = '';
    this.startDate = undefined;
    this.endDate = undefined;
    this.status = 'Pending';
    this.personId = undefined;
    this.page = 1;
    this.loadRequests();
  }

  approve(request: TimeOffRequest): void {
    if (!this.activeCompany?.companyId) return;
    const notes = this.noteText[request.timeOffRequestId] || '';
    this.timeOffService
      .approveTimeOffRequest(this.activeCompany.companyId, request.timeOffRequestId, true, notes)
      .subscribe({
        next: (res) => {
          this.say($localize`:@@time_off_approvals.approved_for:Approved time off for ${request.personName || request.personId}:name:.`);
          // Remove from list if we are showing Pending
          this.requests = this.requests.filter(r => r.timeOffRequestId !== request.timeOffRequestId);
        },
        error: (err) => {
          console.error('Approve failed', err);
          this.say(serverProblem(err, $localize`:@@time_off_approvals.approve_failed:The request wasn't approved. Try again.`));
        }
      });
  }

  deny(request: TimeOffRequest): void {
    if (!this.activeCompany?.companyId) return;
    const notes = this.noteText[request.timeOffRequestId] || '';
    if (!notes || notes.trim().length === 0) {
      this.confirms.ask({
        message: $localize`:@@time_off_approvals.deny_no_notes:Deny without notes?`,
        confirm: $localize`:@@time_off_approvals.deny_yes:Deny request`,
        danger: true,
      }).subscribe((yes) => {
        if (yes) this.sendDeny(request, notes);
      });
      return;
    }
    this.sendDeny(request, notes);
  }

  private sendDeny(request: TimeOffRequest, notes: string): void {
    this.timeOffService
      .approveTimeOffRequest(this.activeCompany.companyId, request.timeOffRequestId, false, notes)
      .subscribe({
        next: (res) => {
          this.say($localize`:@@time_off_approvals.denied_for:Denied time off for ${request.personName || request.personId}:name:.`);
          this.requests = this.requests.filter(r => r.timeOffRequestId !== request.timeOffRequestId);
        },
        error: (err) => {
          console.error('Deny failed', err);
          this.say(serverProblem(err, $localize`:@@time_off_approvals.deny_failed:The request wasn't denied. Try again.`));
        }
      });
  }

  undo(request: TimeOffRequest): void {
    if (!this.activeCompany?.companyId) return;
    const name = request.personName || request.personId;
    const today = new Date();
    const over = requestDay(request.endDate) < new Date(today.getFullYear(), today.getMonth(), today.getDate());
    const question = over
      ? $localize`:@@time_off_approvals.undo_over:Those days are over. Undo it only if the person did work.`
      : $localize`:@@time_off_approvals.undo_confirm:Undo the approval for ${name}:name:? The hours go back to their balance and they are told. What is written in the notes is kept as the reason.`;
    this.confirms.ask({ message: question, confirm: this.undoLabel, danger: true }).subscribe((yes) => {
      if (yes) this.sendUndo(request, over);
    });
  }

  private readonly undoLabel = $localize`:@@time_off_approvals.undo_yes:Undo approval`;

  private sendUndo(request: TimeOffRequest, over: boolean): void {
    this.timeOffService
      .undoTimeOffRequest(this.activeCompany.companyId, request.timeOffRequestId, this.noteText[request.timeOffRequestId] || undefined, over)
      .subscribe({
        next: (res) => {
          const given = res.givenAway.map((s) => {
            // Shift times are the wall clock of the site written as UTC, so the day is read as it stands.
            const day = requestDay(`${s.start.slice(0, 10)}T00:00:00Z`).toLocaleDateString(this.locale, { weekday: 'short', month: 'short', day: 'numeric' });
            return $localize`:@@time_off_approvals.given_away:Their shift on ${day}:day: is already ${s.personName}:name:'s.`;
          });
          this.say([$localize`:@@time_off_approvals.undone:Approval undone.`, ...given].join(' '), given.length ? 10000 : 3000);
          this.loadRequests();
        },
        error: (err) => {
          // The company's day may already be the next one.
          if (err?.error?.code === 'days_over' && !over) {
            this.confirms.ask({
              message: $localize`:@@time_off_approvals.undo_over:Those days are over. Undo it only if the person did work.`,
              confirm: this.undoLabel,
              danger: true,
            }).subscribe((yes) => {
              if (yes) this.sendUndo(request, true);
            });
            return;
          }
          console.error('Undo failed', err);
          this.say(serverProblem(err, $localize`:@@time_off_approvals.undo_failed:The approval wasn't undone. Try again.`));
          this.loadRequests();
        }
      });
  }

  private say(message: string, duration = 3000): void {
    this.snackBar.open(message, $localize`:@@time_off_approvals.close:Close`, { duration });
  }

  loadPtoBalances(): void {
    if (!this.activeCompany?.companyId) return;
    // Fetch balance for each unique person with PTO/Vacation request
    const ptoPersons = new Set<number>();
    this.requests.forEach(r => {
      if (r.type === 'Vacation' || r.type === 'PTO') {
        ptoPersons.add(r.personId);
      }
    });
    ptoPersons.forEach(personId => {
      this.ptoService.getBalance(this.activeCompany.companyId, personId).subscribe({
        next: (bal) => {
          this.ptoBalances[personId] = bal.balance;
        },
        error: () => {
          // silently fail; balance will remain undefined
        }
      });
    });
  }

  getPtoBalance(personId: number): number | undefined {
    return this.ptoBalances[personId];
  }

  formatDate(d: Date | string): string {
    const date = new Date(d);
    return dayTime(date, this.locale);
  }

  days(r: { startDate: Date | string; endDate: Date | string }): string {
    const [from, to] = [r.startDate, r.endDate].map((d) => requestDay(d).toLocaleDateString(this.locale, { weekday: 'short', month: 'short', day: 'numeric', year: 'numeric' }));
    return from === to ? from : `${from} → ${to}`;
  }

  getInitials(name: string): string {
    if (!name) return '?';
    const parts = name.trim().split(' ');
    if (parts.length >= 2) {
      return (parts[0][0] + parts[parts.length - 1][0]).toUpperCase();
    }
    return name.substring(0, 2).toUpperCase();
  }
}
