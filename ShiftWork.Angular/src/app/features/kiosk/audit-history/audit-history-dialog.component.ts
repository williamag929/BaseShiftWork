import { Component, Inject, OnInit, inject, LOCALE_ID } from '@angular/core';
import { CommonModule } from '@angular/common';
import { MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatTabsModule } from '@angular/material/tabs';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { AuditHistoryService } from 'src/app/core/services/audit-history.service';
import {
  AuditHistoryDto,
  AuditHistoryPagedResult,
  AuditHistoryParams,
  AuditEntityType
} from 'src/app/core/models/audit-history.model';
import { AuditHistoryTimelineComponent } from './audit-history-timeline.component';
import { AuditHistoryFiltersComponent, AuditFilterParams } from './audit-history-filters.component';
import { formatDate } from '@angular/common';
import { auditEntityLabel } from './audit-labels';

export interface AuditHistoryDialogData {
  entityName: string;
  entityId: string;
  entityDisplayName: string;
  companyId: string;
}

/**
 * Audit History Dialog Component
 * Main dialog for viewing audit history with filtering and pagination
 */
@Component({
  selector: 'app-audit-history-dialog',
  standalone: true,
  imports: [
    CommonModule,
    MatDialogModule,
    MatButtonModule,
    MatIconModule,
    MatTabsModule,
    MatProgressSpinnerModule,
    MatPaginatorModule,
    AuditHistoryTimelineComponent,
    AuditHistoryFiltersComponent
  ],
  template: `
    <div class="audit-history-dialog">
      <div class="dialog-header">
        <h2 mat-dialog-title>
          <mat-icon>history</mat-icon>
          <ng-container i18n="@@audit.title">Change history: {{ data.entityDisplayName // i18n(ph="name") }}</ng-container>
        </h2>
        <p class="subheader">{{ entityLabel }}</p>
      </div>

      <mat-dialog-content class="dialog-content">
        <!-- Tabs for different history views -->
        <mat-tab-group>
          <!-- Entity Changes Tab -->
          <mat-tab i18n-label="@@audit_history_dialog.entity_changes" label="Entity Changes">
            <div class="tab-content">
              <app-audit-history-filters
                [showEntityTypeFilter]="false"
                (filtersApplied)="onFiltersApplied($event)"
              ></app-audit-history-filters>

              <div *ngIf="loading" class="loading-spinner">
                <mat-spinner diameter="40"></mat-spinner>
                <p i18n="@@audit_history_dialog.loading_audit_history">Loading audit history...</p>
              </div>

              <app-audit-history-timeline
                *ngIf="!loading"
                [items]="auditHistory"
              ></app-audit-history-timeline>

              <mat-paginator
                *ngIf="!loading && totalRecords > 0"
                [length]="totalRecords"
                [pageSize]="pageSize"
                [pageSizeOptions]="[10, 20, 50]"
                (page)="onPageChange($event)"
              ></mat-paginator>

              <div *ngIf="!loading && totalRecords === 0" class="empty-state">
                <mat-icon>history</mat-icon>
                <p i18n="@@audit.none">No changes found</p>
              </div>
            </div>
          </mat-tab>

          <!-- Related Changes Tab (for employees: shifts and schedules) -->
          <mat-tab
            *ngIf="showRelatedEntities"
            i18n-label="@@audit_history_dialog.related_changes_shifts_schedules" label="Related Changes (Shifts & Schedules)"
          >
            <div class="tab-content">
              <app-audit-history-filters
                [showEntityTypeFilter]="true"
                (filtersApplied)="onRelatedFiltersApplied($event)"
              ></app-audit-history-filters>

              <div *ngIf="loadingRelated" class="loading-spinner">
                <mat-spinner diameter="40"></mat-spinner>
                <p i18n="@@audit_history_dialog.loading_related_audit_history">Loading related audit history...</p>
              </div>

              <app-audit-history-timeline
                *ngIf="!loadingRelated"
                [items]="relatedAuditHistory"
              ></app-audit-history-timeline>

              <div *ngIf="!loadingRelated && relatedAuditHistory.length === 0" class="empty-state">
                <mat-icon>history</mat-icon>
                <p i18n="@@audit_history_dialog.no_related_changes_found">No related changes found</p>
              </div>
            </div>
          </mat-tab>

          <!-- Summary Tab -->
          <mat-tab i18n-label="@@audit_history_dialog.summary" label="Summary">
            <div class="tab-content">
              <div class="summary-section">
                <h3 i18n="@@audit_history_dialog.change_statistics">Change Statistics</h3>
                <div class="stats-grid">
                  <div class="stat-card">
                    <div i18n="@@audit_history_dialog.total_changes" class="stat-label">Total Changes</div>
                    <div class="stat-value">{{ totalRecords }}</div>
                  </div>
                  <div class="stat-card">
                    <div i18n="@@audit_history_dialog.created" class="stat-label">Created</div>
                    <div class="stat-value created">{{ countActionType('Created') }}</div>
                  </div>
                  <div class="stat-card">
                    <div i18n="@@audit_history_dialog.updated" class="stat-label">Updated</div>
                    <div class="stat-value updated">{{ countActionType('Updated') }}</div>
                  </div>
                  <div class="stat-card">
                    <div i18n="@@audit_history_dialog.deleted" class="stat-label">Deleted</div>
                    <div class="stat-value deleted">{{ countActionType('Deleted') }}</div>
                  </div>
                </div>
              </div>

              <div class="summary-section">
                <h3 i18n="@@audit_history_dialog.fields_modified">Fields Modified</h3>
                <div class="fields-list">
                  <div
                    *ngFor="let field of getUniqueFields()"
                    class="field-item"
                  >
                    <span class="field-name">{{ field }}</span>
                    <span class="field-count">
                      <ng-container i18n="@@audit.changes">{countFieldChanges(field), plural, =1 {1 change} other {{{ countFieldChanges(field) }} changes}}</ng-container>
                    </span>
                  </div>
                </div>
                <p i18n="@@audit_history_dialog.no_field_level_changes_recorded" *ngIf="getUniqueFields().length === 0" class="no-fields">
                  No field-level changes recorded
                </p>
              </div>

              <div class="summary-section">
                <h3 i18n="@@audit_history_dialog.last_modified">Last Modified</h3>
                <div class="last-modified">
                  <p *ngIf="lastModifiedInfo">
                    <strong i18n="@@audit_history_dialog.by">By:</strong> {{ lastModifiedInfo.userName || lastModifiedInfo.userId }}
                  </p>
                  <p *ngIf="lastModifiedInfo">
                    <strong i18n="@@audit_history_dialog.when">When:</strong> {{ formatFullDate(lastModifiedInfo.actionDate) }}
                  </p>
                  <p i18n="@@audit_history_dialog.no_changes_available" *ngIf="!lastModifiedInfo">No changes available</p>
                </div>
              </div>
            </div>
          </mat-tab>
        </mat-tab-group>
      </mat-dialog-content>

      <mat-dialog-actions align="end">
        <button i18n="@@audit_history_dialog.close" mat-button mat-dialog-close>Close</button>
      </mat-dialog-actions>
    </div>
  `,
  styles: [`
    .audit-history-dialog {
      width: 100%;
      max-width: 1000px;
      max-height: 90vh;
      display: flex;
      flex-direction: column;
    }

    .dialog-header {
      display: flex;
      align-items: center;
      gap: 12px;
      padding: 0 0 16px 0;
      border-bottom: 1px solid var(--lz-line);

      h2 {
        display: flex;
        align-items: center;
        gap: 8px;
        margin: 0;
        font-size: 20px;

        mat-icon {
          font-size: 24px;
          width: 24px;
          height: 24px;
        }
      }
    }

    .subheader {
      margin: 0;
      font-size: 12px;
      color: var(--lz-ink-muted);
    }

    .dialog-content {
      flex: 1;
      overflow-y: auto;
      padding: 20px 0;
    }

    .tab-content {
      padding: 20px;
    }

    .loading-spinner {
      display: flex;
      flex-direction: column;
      align-items: center;
      justify-content: center;
      min-height: 200px;
      gap: 16px;

      p {
        color: var(--lz-ink-muted);
        margin: 0;
      }
    }

    .empty-state {
      text-align: center;
      padding: 60px 20px;
      color: var(--lz-ink-soft);

      mat-icon {
        font-size: 64px;
        width: 64px;
        height: 64px;
        display: block;
        margin: 0 auto 16px;
        opacity: 0.5;
      }

      p {
        margin: 0;
        font-size: 14px;
      }
    }

    .summary-section {
      margin-bottom: 30px;
    }

    .summary-section h3 {
      margin: 0 0 16px 0;
      font-size: 16px;
      color: var(--lz-ink);
      border-bottom: 1px solid var(--lz-line);
      padding-bottom: 8px;
    }

    .stats-grid {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(150px, 1fr));
      gap: 12px;
      margin-bottom: 16px;
    }

    .stat-card {
      background: var(--lz-neutral-bg);
      border: 1px solid var(--lz-line);
      border-radius: 4px;
      padding: 16px;
      text-align: center;
      border-left: 4px solid var(--lz-link);
    }

    .stat-label {
      font-size: 12px;
      color: var(--lz-ink-muted);
      text-transform: uppercase;
      margin-bottom: 8px;
    }

    .stat-value {
      font-size: 24px;
      font-weight: 600;
      color: var(--lz-link);
    }

    .stat-value.created {
      color: var(--lz-success-ink);
    }

    .stat-value.updated {
      color: var(--lz-link);
    }

    .stat-value.deleted {
      color: var(--lz-danger-ink);
    }

    .fields-list {
      display: flex;
      flex-direction: column;
      gap: 8px;
    }

    .field-item {
      display: flex;
      justify-content: space-between;
      align-items: center;
      padding: 12px;
      background: var(--lz-paper-alt);
      border-radius: 4px;
      border-left: 2px solid var(--lz-draft-border);
    }

    .field-name {
      font-weight: 500;
      color: var(--lz-ink);
      flex: 1;
    }

    .field-count {
      font-size: 12px;
      color: var(--lz-ink-soft);
      background: var(--lz-paper);
      padding: 2px 8px;
      border-radius: 12px;
      border: 1px solid var(--lz-line);
    }

    .no-fields {
      text-align: center;
      color: var(--lz-ink-soft);
      font-size: 13px;
      padding: 20px;
      background: var(--lz-neutral-bg);
      border-radius: 4px;
      margin: 0;
    }

    .last-modified {
      background: var(--lz-neutral-bg);
      border-radius: 4px;
      padding: 16px;
      border-left: 3px solid var(--lz-link);

      p {
        margin: 8px 0;
        line-height: 1.5;
      }

      strong {
        color: var(--lz-ink);
      }
    }

    mat-dialog-actions {
      padding: 16px 0 0 0;
      border-top: 1px solid var(--lz-line);
    }

    /* Responsive */
    @media (max-width: 600px) {
      .audit-history-dialog {
        max-width: 100%;
      }

      .tab-content {
        padding: 12px;
      }

      .stats-grid {
        grid-template-columns: repeat(2, 1fr);
      }

      .dialog-header h2 {
        font-size: 16px;
      }
    }
  `]
})
export class AuditHistoryDialogComponent implements OnInit {
  private readonly locale = inject(LOCALE_ID);
  get entityLabel(): string { return auditEntityLabel(this.data.entityName); }
  auditHistory: AuditHistoryDto[] = [];
  relatedAuditHistory: AuditHistoryDto[] = [];
  allAuditHistory: AuditHistoryDto[] = [];
  allRelatedAuditHistory: AuditHistoryDto[] = [];

  loading = false;
  loadingRelated = false;
  totalRecords = 0;
  pageSize = 20;
  currentPage = 1;

  showRelatedEntities = false;
  lastModifiedInfo: AuditHistoryDto | null = null;

  private currentFilters: AuditFilterParams = {};
  private currentRelatedFilters: AuditFilterParams = {};

  constructor(
    @Inject(MAT_DIALOG_DATA) public data: AuditHistoryDialogData,
    private auditService: AuditHistoryService
  ) {}

  ngOnInit(): void {
    this.loadAuditHistory();

    // Show related entities only for Person entity type
    this.showRelatedEntities = this.data.entityName === 'Person';
    if (this.showRelatedEntities) {
      this.loadRelatedAuditHistory();
    }
  }

  private loadAuditHistory(): void {
    this.loading = true;
    const params: AuditHistoryParams = {
      companyId: this.data.companyId,
      entityName: this.data.entityName,
      entityId: this.data.entityId,
      page: this.currentPage,
      pageSize: this.pageSize,
      actionType: this.currentFilters.actionType,
      startDate: this.currentFilters.startDate,
      endDate: this.currentFilters.endDate
    };

    this.auditService.getAuditHistoryForEntity(params).subscribe({
      next: (result: AuditHistoryPagedResult) => {
        this.auditHistory = result.actions || [];
        this.allAuditHistory = result.actions || [];
        this.totalRecords = result.totalCount;
        this.lastModifiedInfo = result.actions && result.actions.length > 0 ? result.actions[0] : null;
        this.loading = false;
      },
      error: () => {
        this.loading = false;
        this.auditHistory = [];
        this.allAuditHistory = [];
        this.totalRecords = 0;
      }
    });
  }

  private loadRelatedAuditHistory(): void {
    if (this.data.entityName !== 'Person') return;

    this.loadingRelated = true;
    this.auditService
      .getRelatedAuditHistory(this.data.companyId, this.data.entityName, this.data.entityId)
      .subscribe({
        next: (items: AuditHistoryDto[]) => {
          this.allRelatedAuditHistory = items || [];
          this.applyRelatedFilters();
          this.loadingRelated = false;
        },
        error: () => {
          this.loadingRelated = false;
          this.allRelatedAuditHistory = [];
          this.relatedAuditHistory = [];
        }
      });
  }

  onPageChange(event: PageEvent): void {
    this.currentPage = event.pageIndex + 1;
    this.pageSize = event.pageSize;
    this.loadAuditHistory();
  }

  onFiltersApplied(filters: AuditFilterParams): void {
    this.currentFilters = filters;
    this.currentPage = 1;
    this.loadAuditHistory();
  }

  onRelatedFiltersApplied(filters: AuditFilterParams): void {
    this.currentRelatedFilters = filters;
    this.applyRelatedFilters();
  }

  private applyRelatedFilters(): void {
    let filtered = [...this.allRelatedAuditHistory];

    if (this.currentRelatedFilters.actionType) {
      filtered = filtered.filter(
        item => item.actionType === this.currentRelatedFilters.actionType
      );
    }

    if (this.currentRelatedFilters.entityType) {
      filtered = filtered.filter(
        item => item.entityName === this.currentRelatedFilters.entityType
      );
    }

    if (this.currentRelatedFilters.startDate) {
      const startDate = new Date(this.currentRelatedFilters.startDate);
      filtered = filtered.filter(item => new Date(item.actionDate) >= startDate);
    }

    if (this.currentRelatedFilters.endDate) {
      const endDate = new Date(this.currentRelatedFilters.endDate);
      endDate.setHours(23, 59, 59, 999);
      filtered = filtered.filter(item => new Date(item.actionDate) <= endDate);
    }

    this.relatedAuditHistory = filtered;
  }

  countActionType(actionType: string): number {
    if (!this.allAuditHistory || !Array.isArray(this.allAuditHistory)) {
      return 0;
    }
    return this.allAuditHistory.filter(item => item.actionType === actionType).length;
  }

  getUniqueFields(): string[] {
    if (!this.allAuditHistory || !Array.isArray(this.allAuditHistory)) {
      return [];
    }
    const fields = new Set<string>();
    this.allAuditHistory.forEach(item => {
      if (item.fieldName) {
        fields.add(item.fieldName);
      }
    });
    return Array.from(fields).sort();
  }

  countFieldChanges(fieldName: string): number {
    if (!this.allAuditHistory || !Array.isArray(this.allAuditHistory)) {
      return 0;
    }
    return this.allAuditHistory.filter(item => item.fieldName === fieldName).length;
  }

  formatFullDate(date: Date | string): string {
    const d = new Date(date);
    return formatDate(d, 'medium', this.locale);
  }
}
