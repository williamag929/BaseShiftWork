import { Component, EventEmitter, Input, Output } from '@angular/core';
import { AnalyticsDrilldownRow } from '../../../../core/models/analytics.model';

@Component({
  standalone: false,
  selector: 'app-drilldown-table',
  template: `
    <div class="dd-card">
      <div class="dd-head">
        <div class="dd-title">
          <mat-icon>table_rows</mat-icon>
          <span i18n="@@analytics.drilldown_title">Underlying rows</span>
          <span class="dd-context" *ngIf="bucket"> · {{ bucket }}</span>
        </div>
        <div class="dd-actions">
          <button mat-stroked-button (click)="exportCsv.emit()" [disabled]="total === 0">
            <mat-icon>download</mat-icon>
            <span i18n="@@analytics.export_csv">Export CSV</span>
          </button>
          <button mat-icon-button (click)="close.emit()" i18n-aria-label="@@drilldown_table.close" aria-label="Close">
            <mat-icon>close</mat-icon>
          </button>
        </div>
      </div>

      <div class="dd-scroll">
        <table mat-table [dataSource]="rows" class="dd-table">
          <ng-container matColumnDef="day">
            <th mat-header-cell *matHeaderCellDef i18n="@@analytics.col_day">Day</th>
            <td mat-cell *matCellDef="let r">{{ r.day | date: 'mediumDate' }}</td>
          </ng-container>
          <ng-container matColumnDef="person">
            <th mat-header-cell *matHeaderCellDef i18n="@@analytics.col_person">Person</th>
            <td mat-cell *matCellDef="let r">{{ r.personName }}</td>
          </ng-container>
          <ng-container matColumnDef="location">
            <th mat-header-cell *matHeaderCellDef i18n="@@analytics.col_location">Location</th>
            <td mat-cell *matCellDef="let r">{{ r.locationName }}</td>
          </ng-container>
          <ng-container matColumnDef="scheduled">
            <th mat-header-cell *matHeaderCellDef class="num" i18n="@@analytics.col_scheduled">Scheduled</th>
            <td mat-cell *matCellDef="let r" class="num">{{ r.scheduledHours | number: '1.0-2' }}</td>
          </ng-container>
          <ng-container matColumnDef="worked">
            <th mat-header-cell *matHeaderCellDef class="num" i18n="@@analytics.col_worked">Worked</th>
            <td mat-cell *matCellDef="let r" class="num">{{ r.workedHours | number: '1.0-2' }}</td>
          </ng-container>
          <ng-container matColumnDef="variance">
            <th mat-header-cell *matHeaderCellDef class="num" i18n="@@analytics.col_variance">Variance</th>
            <td mat-cell *matCellDef="let r" class="num" [ngClass]="r.varianceHours < 0 ? 'neg' : 'pos'">
              {{ r.varianceHours | number: '1.0-2' }}
            </td>
          </ng-container>
          <ng-container matColumnDef="status">
            <th mat-header-cell *matHeaderCellDef i18n="@@analytics.col_status">Status</th>
            <td mat-cell *matCellDef="let r">
              <span class="badge" [ngClass]="'st-' + r.status">{{ statusLabel(r.status) }}</span>
            </td>
          </ng-container>
          <tr mat-header-row *matHeaderRowDef="columns"></tr>
          <tr mat-row *matRowDef="let row; columns: columns"></tr>
        </table>

        <div class="dd-empty" *ngIf="total === 0" i18n="@@analytics.drilldown_empty">
          No rows for this selection.
        </div>
      </div>

      <mat-paginator
        [length]="total"
        [pageIndex]="page - 1"
        [pageSize]="pageSize"
        [pageSizeOptions]="[10, 25, 50, 100]"
        (page)="onPage($event)">
      </mat-paginator>
    </div>
  `,
  styles: [`
    .dd-card { background: var(--lz-paper); border: 1px solid color-mix(in srgb, var(--lz-navy-900) 8%, transparent); border-radius: 14px; overflow: hidden; }
    .dd-head { display: flex; align-items: center; justify-content: space-between; padding: 12px 16px; border-bottom: 1px solid var(--lz-line); }
    .dd-title { display: flex; align-items: center; gap: 8px; font-weight: 600; color: var(--lz-ink); }
    .dd-title mat-icon { color: var(--lz-ink-soft); }
    .dd-context { color: var(--lz-ink); font-weight: 500; }
    .dd-actions { display: flex; align-items: center; gap: 4px; }
    .dd-scroll { overflow-x: auto; }
    .dd-table { width: 100%; }
    .num { text-align: right; font-variant-numeric: tabular-nums; }
    td.neg { color: var(--lz-danger-ink); } td.pos { color: var(--lz-success-ink); }
    .badge { padding: 2px 8px; border-radius: 999px; font-size: 12px; font-weight: 600; }
    .st-on-time { background: var(--lz-success-bg); color: var(--lz-success-ink); }
    .st-late { background: var(--lz-draft-bg-1); color: var(--lz-amber-ink); }
    .st-no-show { background: var(--lz-danger-bg); color: var(--lz-danger-ink); }
    .st-open { background: var(--lz-draft-bg-1); color: var(--lz-amber-ink); }
    .st-unscheduled { background: var(--lz-neutral-bg); color: var(--lz-ink); }
    .dd-empty { padding: 28px; text-align: center; color: var(--lz-ink-soft); }
  `],
})
export class DrilldownTableComponent {
  @Input() rows: AnalyticsDrilldownRow[] = [];
  @Input() total = 0;
  @Input() page = 1;
  @Input() pageSize = 25;
  @Input() bucket: string | null = null;

  @Output() pageChange = new EventEmitter<{ page: number; pageSize: number }>();
  @Output() exportCsv = new EventEmitter<void>();
  @Output() close = new EventEmitter<void>();

  columns = ['day', 'person', 'location', 'scheduled', 'worked', 'variance', 'status'];

  onPage(e: { pageIndex: number; pageSize: number }) {
    this.pageChange.emit({ page: e.pageIndex + 1, pageSize: e.pageSize });
  }

  statusLabel(status: string): string {
    switch (status) {
      case 'on-time': return $localize`:@@analytics.status_on_time:On time`;
      case 'late': return $localize`:@@analytics.status_late:Late`;
      case 'no-show': return $localize`:@@analytics.status_no_show:No show`;
      case 'open': return $localize`:@@analytics.status_open:Open`;
      case 'unscheduled': return $localize`:@@analytics.status_unscheduled:Unscheduled`;
      default: return status;
    }
  }
}
