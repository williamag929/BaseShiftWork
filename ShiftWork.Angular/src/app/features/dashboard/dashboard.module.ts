import { DayTimePipe, TimePipe } from 'src/app/shared/times';
import { NgModule } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule, Routes } from '@angular/router';
import { FormsModule } from '@angular/forms';

import { DashboardComponent } from './dashboard.component';
import { PeopleComponent } from './people/people.component';
import { AreasComponent } from './areas/areas.component';
import { LocationsComponent } from './locations/locations.component';
import { ScheduleComponent } from './schedule/schedule.component';
import { TasksComponent } from './tasks/tasks.component';
import { CrewsComponent } from './crews/crews.component';
import { CalendarModule, DateAdapter } from 'angular-calendar';
import { FullCalendarModule } from '@fullcalendar/angular';
import { ReactiveFormsModule } from '@angular/forms';
import { share } from 'rxjs';
import { SharedModule } from 'src/app/shared/shared.module';
import { ScheduleGridComponent } from './schedule-grid/schedule-grid.component';
import { MatDialogModule } from '@angular/material/dialog';
import { DashboardOverviewComponent } from './overview/overview.component';

// Import Audit History Components
import { AuditHistoryButtonComponent } from '../kiosk/audit-history/audit-history-button.component';
import { AuditHistoryDialogComponent } from '../kiosk/audit-history/audit-history-dialog.component';
import { AuditHistoryTimelineComponent } from '../kiosk/audit-history/audit-history-timeline.component';
import { AuditHistoryFiltersComponent } from '../kiosk/audit-history/audit-history-filters.component';

// Guided tour
import { TourOverlayComponent } from 'src/app/shared/tour/tour-overlay.component';


export const DASHBOARD_ROUTES: Routes = [
  {
    path: '',
    component: DashboardComponent,
    children: [
      { path: '', component: DashboardOverviewComponent },
      { path: 'overview', component: DashboardOverviewComponent },
      { path: 'profiles', loadChildren: () => import('./profiles/profiles.module').then(m => m.ProfilesModule) },
      { path: 'people', component: PeopleComponent },
      { path: 'areas', component: AreasComponent },
      { path: 'locations', component: LocationsComponent },
      { path: 'schedule', component: ScheduleComponent },
      { path: 'schedule-grid', component: ScheduleGridComponent },
      { path: 'time-off-approvals', loadComponent: () => import('./time-off-approvals.component').then(m => m.TimeOffApprovalsComponent) },
      { path: 'people-management', loadComponent: () => import('./people-management.component').then(m => m.PeopleManagementComponent) },
      { path: 'tasks', component: TasksComponent },
      { path: 'crews', component: CrewsComponent },
      { path: 'clock-shift', loadComponent: () => import('./clock-shift/clock-shift.component').then(m => m.ClockShiftComponent) },
      { path: 'shiftsummaries', loadComponent: () => import('./shiftsummaries/shiftsummaries.component').then(m => m.ShiftsummariesComponent) },
      { path: 'company-settings', loadComponent: () => import('./company-settings.component').then(m => m.CompanySettingsComponent) },
      { path: 'billing', loadComponent: () => import('./billing/billing.component').then(m => m.BillingComponent) },
      { path: 'active-sites', loadComponent: () => import('./active-sites/active-sites.component').then(m => m.ActiveSitesComponent) },
      { path: 'bulletins', loadChildren: () => import('./bulletins/bulletins.module').then(m => m.BulletinsModule) },
      { path: 'daily-reports', loadChildren: () => import('./daily-reports/daily-reports.module').then(m => m.DailyReportsModule) },
      { path: 'documents', loadChildren: () => import('./documents/documents.module').then(m => m.DocumentsModule) },
      { path: 'credentials', loadComponent: () => import('./credentials/credentials.component').then(m => m.CredentialsComponent) },
      { path: 'analytics', loadChildren: () => import('./analytics/analytics.module').then(m => m.AnalyticsModule) },
      { path: 'cost-codes', loadChildren: () => import('./cost-codes/cost-codes.module').then(m => m.CostCodesModule) },
      { path: 'procore', loadChildren: () => import('./procore/procore.module').then(m => m.ProcoreModule) },
      { path: 'safety', loadChildren: () => import('./safety/safety.module').then(m => m.SafetyModule) },
      { path: 'site-access', loadComponent: () => import('./site-access/site-access.component').then(m => m.SiteAccessComponent) },
      { path: 'tablets', loadComponent: () => import('./tablets/tablets.component').then(m => m.TabletsComponent) },
    ]
  }
];

@NgModule({
  declarations: [
    AreasComponent,
    //TasksComponent,
    PeopleComponent,
    LocationsComponent,
    DashboardComponent,
    CrewsComponent,
    DashboardOverviewComponent
  ],
  imports: [ DayTimePipe, TimePipe,
    CommonModule,
    FormsModule,
    SharedModule,
    FullCalendarModule,
    RouterModule.forChild(DASHBOARD_ROUTES),
    MatDialogModule,
    // Import Audit History Components (standalone)
    AuditHistoryButtonComponent,
    AuditHistoryDialogComponent,
    AuditHistoryTimelineComponent,
    AuditHistoryFiltersComponent,
    // Guided tour (standalone)
    TourOverlayComponent,
    // TODO: ProfilesComponent is standalone, and cannot be declared in an NgModule. Did you mean to import it instead?
  ],
  providers: [
    // DateAdapter, // Uncomment if you need a custom date adapter
  ],
  bootstrap: [DashboardComponent]

})
export class DashboardModule { }
