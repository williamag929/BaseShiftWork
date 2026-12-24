import { Component, OnDestroy, OnInit } from '@angular/core';
import { Store } from '@ngrx/store';
import { Observable, Subject, combineLatest, forkJoin, of } from 'rxjs';
import { catchError, map, switchMap, takeUntil } from 'rxjs/operators';
import { AppState } from 'src/app/store/app.state';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { ActiveSiteService } from 'src/app/core/services/active-site.service';
import { PermissionService } from 'src/app/core/services/permission.service';
import { OvertimeOutlook, SummaryShiftService } from 'src/app/core/services/summary-shift.service';
import { TimeOffRequestService } from 'src/app/core/services/time-off-request.service';
import { ActiveSiteStatus } from 'src/app/core/models/active-site-status.model';

export interface OverviewTask { id: string; label: string; count: number; route: string; }

@Component({
  selector: 'app-dashboard-overview',
  templateUrl: './overview.component.html',
  styleUrls: ['./overview.component.css'],
  standalone: false
})
export class DashboardOverviewComponent implements OnInit, OnDestroy {
  loading = false;
  updatedAt: Date | null = null;
  tasks: OverviewTask[] = [];
  /** Null = the role can't see it, or it couldn't be loaded. */
  working: ActiveSiteStatus[] | null = null;
  outlook: OvertimeOutlook | null = null;
  failed = false;
  /** False when the role can see none of this page. */
  hasAccess = true;

  private companyId: string | null = null;
  private readonly refresh$ = new Subject<void>();
  private readonly destroy$ = new Subject<void>();

  constructor(
    private store: Store<AppState>,
    private permissions: PermissionService,
    private sites: ActiveSiteService,
    private summaries: SummaryShiftService,
    private timeOff: TimeOffRequestService
  ) {}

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
    this.working = this.outlook = this.updatedAt = null;
    this.failed = false;
  }

  private load(companyId: string): Observable<void> {
    this.loading = true;
    let failed = false;
    const read = <T>(permission: string, source: () => Observable<T>): Observable<T | null> =>
      !this.permissions.hasPermission(permission) ? of(null) : source().pipe(catchError(() => { failed = true; return of(null); }));

    this.hasAccess = ['active-sites.view', 'schedule-shift-summaries.read', 'timeoff-requests.read'].some(p => this.permissions.hasPermission(p));

    return forkJoin({
      attendance: read('active-sites.view', () => this.sites.getAttendanceNow(companyId)),
      sites: read('active-sites.view', () => this.sites.getActiveSiteStatus(companyId)),
      daysToApprove: read('schedule-shift-summaries.read', () => this.countDaysToApprove(companyId)),
      outlook: read('schedule-shift-summaries.read', () => this.summaries.getOvertimeOutlook(companyId)),
      // Without the permission to answer, the list holds only one's own.
      requests: read('timeoff-requests.approve', () => this.timeOff.getTimeOffRequests(companyId, undefined, 'Pending')),
    }).pipe(map(({ attendance, sites, daysToApprove, outlook, requests }) => {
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
