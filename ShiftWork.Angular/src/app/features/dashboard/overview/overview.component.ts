import { serverProblem } from 'src/app/shared/server-problem';
import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import { Component, LOCALE_ID, OnDestroy, OnInit, inject } from '@angular/core';
import { Store } from '@ngrx/store';
import { Observable, Subject, combineLatest, forkJoin, of, throwError } from 'rxjs';
import { catchError, map, switchMap, takeUntil } from 'rxjs/operators';
import { AppState } from 'src/app/store/app.state';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { ActiveSiteService } from 'src/app/core/services/active-site.service';
import { PermissionService } from 'src/app/core/services/permission.service';
import { OvertimeOutlook, SummaryShiftService } from 'src/app/core/services/summary-shift.service';
import { TimeOffRequestService } from 'src/app/core/services/time-off-request.service';
import { ReplacementRequestService } from 'src/app/core/services/replacement-request.service';
import { ShiftConflict, WaitingOffer } from 'src/app/core/models/replacement-request.model';
import { whyText } from '../schedule-grid/why-text';
import { ActiveSiteStatus } from 'src/app/core/models/active-site-status.model';

export interface OverviewTask { id: string; label: string; count: number; route: string; }

@Component({
  selector: 'app-dashboard-overview',
  templateUrl: './overview.component.html',
  styleUrls: ['./overview.component.css'],
  standalone: false
})
export class DashboardOverviewComponent implements OnInit, OnDestroy {
  private readonly confirms = inject(ConfirmService);
  loading = false;
  updatedAt: Date | null = null;
  tasks: OverviewTask[] = [];
  /** Null = the role can't see it, or it couldn't be loaded. */
  working: ActiveSiteStatus[] | null = null;
  outlook: OvertimeOutlook | null = null;
  failed = false;
  /** False when the role can see none of this page. */
  hasAccess = true;
  /** Who said yes to a shift and waits to be given it. */
  yeses: WaitingOffer[] = [];
  giving = false;
  problem = '';

  private readonly locale = inject(LOCALE_ID);

  private companyId: string | null = null;
  private readonly refresh$ = new Subject<void>();
  private readonly destroy$ = new Subject<void>();

  constructor(
    private store: Store<AppState>,
    private permissions: PermissionService,
    private sites: ActiveSiteService,
    private summaries: SummaryShiftService,
    private timeOff: TimeOffRequestService,
    private replacements: ReplacementRequestService
  ) {}

  why(c: ShiftConflict): string {
    return whyText(c, this.locale);
  }

  blocked(w: WaitingOffer): boolean {
    return w.why.some(c => c.blocking);
  }

  give(w: WaitingOffer): void {
    const companyId = this.companyId;
    if (!companyId || this.giving) return;
    const question = w.isRest
      ? $localize`:@@replacement.confirm_give_rest:This shift has started: ${w.name}:NAME: gets only what is left of it. Give it?`
      : $localize`:@@replacement.confirm_give:Give this shift to ${w.name}:NAME:?`;
    this.confirms.ask({
      message: question,
      confirm: $localize`:@@replacement.confirm_give_yes:Give shift`,
    }).subscribe((yes) => {
      if (yes) this.sendGive(companyId, w);
    });
  }

  private sendGive(companyId: string, w: WaitingOffer): void {
    this.giving = true;
    this.problem = '';
    const told = (x: WaitingOffer) => JSON.stringify([x.version, x.why]);
    const changed = $localize`:@@overview.yes_changed:The shift changed. Nothing was saved: look at it again.`;
    // What is confirmed has to be what is on the screen, and a new warning was not on it.
    this.replacements.getWaitingOffers(companyId).pipe(
      switchMap(now => {
        const same = now.find(x => x.requestId === w.requestId && x.personId === w.personId);
        if (!same || told(same) !== told(w)) return throwError(() => ({ error: { code: 'changed' } }));
        return this.replacements.accept(companyId, w.requestId, w.personId, true, w.version);
      }),
      takeUntil(this.destroy$),
    ).subscribe({
      next: () => {
        this.giving = false;
        this.refresh();
      },
      error: err => {
        this.giving = false;
        this.problem = err.error?.code === 'changed' ? changed
          : serverProblem(err, $localize`:@@replacement.failed:That didn't work. Try again.`);
        this.refresh();
      },
    });
  }

  ngOnInit(): void {
    // A newer load replaces the one in flight, so another company's numbers never land here.
    this.refresh$.pipe(switchMap(() => this.load(this.companyId!)), takeUntil(this.destroy$)).subscribe();
    combineLatest([this.store.select(selectActiveCompany), this.permissions.permissions$])
      .pipe(takeUntil(this.destroy$))
      .subscribe(([company, claims]: [any, unknown]) => {
        if (!company?.companyId || !claims) return;
        if (company.companyId !== this.companyId) this.clear();
        this.companyId = company.companyId;
        this.refresh();
      });
  }

  ngOnDestroy(): void {
    this.destroy$.next();
    this.destroy$.complete();
  }

  refresh(): void {
    if (this.companyId) this.refresh$.next();
  }

  get workingCount(): number {
    return (this.working ?? []).reduce((sum, site) => sum + site.onShiftCount, 0);
  }

  private clear(): void {
    this.tasks = [];
    this.yeses = [];
    this.problem = '';
    this.working = this.outlook = this.updatedAt = null;
    this.failed = false;
  }

  private load(companyId: string): Observable<void> {
    this.loading = true;
    let failed = false;
    const read = <T>(permission: string, source: () => Observable<T>): Observable<T | null> =>
      !this.permissions.hasPermission(permission) ? of(null) : source().pipe(catchError(() => { failed = true; return of(null); }));

    const has = (p: string) => this.permissions.hasPermission(p);
    const confirms = has('schedules.update') || (has('replacement-requests.update') && has('replacement-requests.read'));
    this.hasAccess = confirms || ['active-sites.view', 'schedule-shift-summaries.read', 'timeoff-requests.read'].some(has);

    return forkJoin({
      yeses: !confirms ? of(null) : this.replacements.getWaitingOffers(companyId).pipe(catchError(() => { failed = true; return of(null); })),
      attendance: read('active-sites.view', () => this.sites.getAttendanceNow(companyId)),
      sites: read('active-sites.view', () => this.sites.getActiveSiteStatus(companyId)),
      daysToApprove: read('schedule-shift-summaries.read', () => this.countDaysToApprove(companyId)),
      outlook: read('schedule-shift-summaries.read', () => this.summaries.getOvertimeOutlook(companyId)),
      // Without the permission to answer, the list holds only one's own.
      requests: read('timeoff-requests.approve', () => this.timeOff.getTimeOffRequests(companyId, undefined, 'Pending')),
    }).pipe(map(({ yeses, attendance, sites, daysToApprove, outlook, requests }) => {
      this.yeses = yeses ?? [];
      this.tasks = [
        { id: 'notArrived', label: $localize`:@@overview.not_arrived:People who haven't clocked in`, count: attendance?.notArrived.length ?? 0, route: '/dashboard/active-sites' },
        { id: 'notOut', label: $localize`:@@overview.not_out:People who haven't clocked out`, count: attendance?.notOut.length ?? 0, route: '/dashboard/active-sites' },
        { id: 'days', label: $localize`:@@overview.days_to_approve:Days of work to approve`, count: daysToApprove ?? 0, route: '/dashboard/shiftsummaries' },
        { id: 'timeOff', label: $localize`:@@overview.requests:Time off requests to answer`, count: requests?.length ?? 0, route: '/dashboard/time-off-approvals' },
      ].filter(task => task.count > 0);
      this.working = sites?.filter(site => site.onShiftCount > 0) ?? null;
      this.outlook = outlook;
      this.failed = failed;
      this.updatedAt = new Date();
      this.loading = false;
    }));
  }

  /** From the start of the previous pay period to yesterday: today is still being worked. */
  private countDaysToApprove(companyId: string): Observable<number> {
    const yesterday = new Date();
    yesterday.setDate(yesterday.getDate() - 1);
    const until = `${yesterday.getFullYear()}-${String(yesterday.getMonth() + 1).padStart(2, '0')}-${String(yesterday.getDate()).padStart(2, '0')}`;
    return this.summaries.getPayPeriods(companyId).pipe(
      switchMap(periods => this.summaries.getSummaryShifts(companyId, periods.previous.start, until)),
      map(rows => new Set(rows.filter(r => (r.status ?? 'shifted') === 'shifted').map(r => `${r.personId}|${r.day}`)).size));
  }
}
