import { Component, EventEmitter, Input, OnInit, Output } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ReactiveFormsModule, FormBuilder, FormGroup } from '@angular/forms';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatNativeDateModule } from '@angular/material/core';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatSelectModule } from '@angular/material/select';
import { MatInputModule } from '@angular/material/input';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { AuditActionType, AuditEntityType } from 'src/app/core/models/audit-history.model';
import { auditEntityLabel } from './audit-labels';

export interface AuditFilterParams {
  actionType?: string;
  startDate?: Date;
  endDate?: Date;
  entityType?: string;
}

/**
 * Audit History Filters Component
 * Provides filtering options for audit records
 */
@Component({
  selector: 'app-audit-history-filters',
  standalone: true,
  imports: [
    CommonModule,
    ReactiveFormsModule,
    MatDatepickerModule,
    MatNativeDateModule,
    MatFormFieldModule,
    MatSelectModule,
    MatInputModule,
    MatButtonModule,
    MatIconModule
  ],
  template: `
    <form [formGroup]="filterForm" class="audit-filters">
      <div class="filters-row">
        <mat-form-field appearance="outline" class="filter-field">
          <mat-label i18n="@@audit_history_filters.action_type">Action Type</mat-label>
          <mat-select formControlName="actionType">
            <mat-option i18n="@@audit_history_filters.all_actions" value="">All Actions</mat-option>
            <mat-option i18n="@@audit_history_filters.created" value="Created">Created</mat-option>
            <mat-option i18n="@@audit_history_filters.updated" value="Updated">Updated</mat-option>
            <mat-option i18n="@@audit_history_filters.deleted" value="Deleted">Deleted</mat-option>
          </mat-select>
        </mat-form-field>

        <mat-form-field appearance="outline" class="filter-field">
          <mat-label i18n="@@audit_history_filters.entity_type">Entity Type</mat-label>
          <mat-select formControlName="entityType">
            <mat-option i18n="@@audit_history_filters.all_entities" value="">All Entities</mat-option>
            <mat-option *ngFor="let entity of entityTypes" [value]="entity">
              {{ entityLabel(entity) }}
            </mat-option>
          </mat-select>
        </mat-form-field>

        <mat-form-field appearance="outline" class="filter-field">
          <mat-label i18n="@@audit_history_filters.from_date">From Date</mat-label>
          <input
            matInput
            [matDatepicker]="startPicker"
            formControlName="startDate"
            readonly
          />
          <mat-datepicker-toggle matSuffix [for]="startPicker"></mat-datepicker-toggle>
          <mat-datepicker #startPicker></mat-datepicker>
        </mat-form-field>

        <mat-form-field appearance="outline" class="filter-field">
          <mat-label i18n="@@audit_history_filters.to_date">To Date</mat-label>
          <input
            matInput
            [matDatepicker]="endPicker"
            formControlName="endDate"
            readonly
          />
          <mat-datepicker-toggle matSuffix [for]="endPicker"></mat-datepicker-toggle>
          <mat-datepicker #endPicker></mat-datepicker>
        </mat-form-field>
      </div>

      <div class="filter-actions">
        <button
          mat-raised-button
          color="primary"
          (click)="onApplyFilters()"
          class="apply-btn"
        >
          <mat-icon>filter_list</mat-icon>
          <ng-container i18n="@@audit_history_filters.apply_filters">Apply Filters</ng-container>
        </button>
        <button
          mat-stroked-button
          (click)="onResetFilters()"
          class="reset-btn"
        >
          <mat-icon>clear</mat-icon>
          <ng-container i18n="@@audit_history_filters.reset">Reset</ng-container>
        </button>
      </div>

      <div class="filter-info">
        <small *ngIf="hasActiveFilters()">
          <ng-container i18n="@@audit_history_filters.showing_filtered_results">Showing filtered results •</ng-container> <a i18n="@@audit_history_filters.clear_filters" (click)="onResetFilters()" class="reset-link">Clear filters</a>
        </small>
        <small i18n="@@audit_history_filters.no_filters_applied" *ngIf="!hasActiveFilters()">
          No filters applied
        </small>
      </div>
    </form>
  `,
  styles: [`
    .audit-filters {
      background: var(--lz-paper-alt);
      border: 1px solid var(--lz-line);
      border-radius: 4px;
      padding: 16px;
      margin-bottom: 20px;
    }

    .filters-row {
      display: flex;
      gap: 16px;
      margin-bottom: 16px;
      flex-wrap: wrap;
    }

    .filter-field {
      flex: 1;
      min-width: 200px;
      max-width: 250px;
    }

    .filter-actions {
      display: flex;
      gap: 10px;
      margin-bottom: 12px;
    }

    .apply-btn, .reset-btn {
      display: flex;
      align-items: center;
      gap: 6px;
    }

    .filter-info {
      font-size: 12px;
      color: var(--lz-ink-muted);
      padding-top: 8px;
      border-top: 1px solid var(--lz-line);
    }

    .reset-link {
      color: var(--lz-link);
      cursor: pointer;
      text-decoration: underline;

      &:hover {
        color: var(--lz-link);
      }
    }

    /* Responsive */
    @media (max-width: 1200px) {
      .filters-row {
        flex-direction: column;
      }

      .filter-field {
        max-width: 100%;
      }
    }

    @media (max-width: 600px) {
      .audit-filters {
        padding: 12px;
      }

      .filters-row {
        gap: 12px;
      }

      .filter-actions {
        flex-direction: column;
      }

      .apply-btn, .reset-btn {
        width: 100%;
        justify-content: center;
      }
    }
  `]
})
export class AuditHistoryFiltersComponent implements OnInit {
  @Output() filtersApplied = new EventEmitter<AuditFilterParams>();
  @Input() showEntityTypeFilter = false;

  filterForm: FormGroup;
  entityTypes = Object.values(AuditEntityType);
  readonly entityLabel = auditEntityLabel;
  actionTypes = Object.values(AuditActionType);

  constructor(private fb: FormBuilder) {
    this.filterForm = this.fb.group({
      actionType: [''],
      entityType: [''],
      startDate: [null],
      endDate: [null]
    });
  }

  ngOnInit(): void {
    // Set default date range to last 30 days
    const endDate = new Date();
    const startDate = new Date();
    startDate.setDate(startDate.getDate() - 30);

    this.filterForm.patchValue({
      startDate: startDate,
      endDate: endDate
    });
  }

  onApplyFilters(): void {
    const filterParams: AuditFilterParams = {
      actionType: this.filterForm.get('actionType')?.value || undefined,
      entityType: this.filterForm.get('entityType')?.value || undefined,
      startDate: this.filterForm.get('startDate')?.value,
      endDate: this.filterForm.get('endDate')?.value
    };

    this.filtersApplied.emit(filterParams);
  }

  onResetFilters(): void {
    const endDate = new Date();
    const startDate = new Date();
    startDate.setDate(startDate.getDate() - 30);

    this.filterForm.reset({
      actionType: '',
      entityType: '',
      startDate: startDate,
      endDate: endDate
    });

    this.onApplyFilters();
  }

  hasActiveFilters(): boolean {
    const actionType = this.filterForm.get('actionType')?.value;
    const entityType = this.filterForm.get('entityType')?.value;
    return !!(actionType || entityType);
  }
}
