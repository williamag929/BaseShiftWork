import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import '@angular/localize/init';
import { Component, OnInit, inject } from '@angular/core';
import { Store } from '@ngrx/store';
import { take } from 'rxjs/operators';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { Router } from '@angular/router';
import { BillingService } from '../../core/services/billing.service';
import { RegistrationService, SandboxStatusResponse } from '../../core/services/registration.service';
import { AppState } from '../../store/app.state';
import { selectActiveCompany } from '../../store/company/company.selectors';

@Component({
  standalone: true,
  imports: [CommonModule, RouterModule],
  selector: 'app-onboarding',
  templateUrl: './onboarding.component.html',
  styleUrls: ['./onboarding.component.css']
})
export class OnboardingComponent implements OnInit {
  private readonly confirms = inject(ConfirmService);
  companyId = '';
  sandboxStatus: SandboxStatusResponse | null = null;
  isLoading = false;
  actionInProgress: 'hide' | 'reset' | 'delete' | null = null;
  successMessage = '';
  errorMessage = '';
  /** Set while the company is on its signup trial; drives the plan banner copy. */
  trialEndsAt: Date | null = null;

  readonly nextSteps: { icon: string; title: string; description: string; link?: string }[] = [
    {
      icon: 'fa-map-marker',
      title: $localize`:@@auth.onboarding.step_location_title:Add your first location`,
      description: $localize`:@@auth.onboarding.step_location_desc:The site where your team works.`,
      link: '/dashboard/locations'
    },
    {
      icon: 'fa-users',
      title: $localize`:@@auth.onboarding.step_people_title:Invite your team`,
      description: $localize`:@@auth.onboarding.step_people_desc:Employees get an email invite to the mobile app.`,
      link: '/dashboard/people'
    },
    {
      icon: 'fa-calendar',
      title: $localize`:@@auth.onboarding.step_schedule_title:Schedule a shift`,
      description: $localize`:@@auth.onboarding.step_schedule_desc:Assign someone to a location and time.`,
      link: '/dashboard/schedule-grid'
    },
    {
      icon: 'fa-clock-o',
      title: $localize`:@@auth.onboarding.step_clock_title:Clock in`,
      description: $localize`:@@auth.onboarding.step_clock_desc:Employees clock in from the mobile app or a kiosk tablet.`
    }
  ];

  readonly hideDemoLabel  = $localize`:@@auth.onboarding.hide_demo:Hide demo data`;
  readonly hidingLabel    = $localize`:@@auth.onboarding.hiding:Hiding…`;
  readonly resetDemoLabel = $localize`:@@auth.onboarding.reset_demo:Reset to defaults`;
  readonly resettingLabel = $localize`:@@auth.onboarding.resetting:Resetting…`;
  readonly removeDemoLabel = $localize`:@@auth.onboarding.remove_demo:Remove permanently`;
  readonly removingLabel  = $localize`:@@auth.onboarding.removing:Removing…`;

  constructor(
    private registrationService: RegistrationService,
    private billing: BillingService,
    private store: Store<AppState>,
    private router: Router
  ) {}

  ngOnInit(): void {
    // From the session, so it also works when the link in the email opens in another browser.
    this.store.select(selectActiveCompany).pipe(take(1)).subscribe((company) => {
      if (!company) return;
      this.companyId = company.companyId;
      this.loadSandboxStatus();
      this.billing.getSummary(this.companyId).subscribe({
        next: (summary) => (this.trialEndsAt = summary.isTrial && summary.trialEndsAt ? new Date(summary.trialEndsAt) : null),
        error: () => {},
      });
    });
  }

  loadSandboxStatus(): void {
    this.isLoading = true;
    this.registrationService.getSandboxStatus(this.companyId).subscribe({
      next: (status) => {
        this.sandboxStatus = status;
        this.isLoading = false;
      },
      error: () => {
        this.isLoading = false;
      }
    });
  }

  hideSandboxData(): void {
    this.clearMessages();
    this.actionInProgress = 'hide';
    this.registrationService.hideSandboxData(this.companyId, ['All']).subscribe({
      next: () => {
        this.successMessage = $localize`:@@auth.onboarding.sandbox_hidden_ok:Demo data has been hidden.`;
        this.actionInProgress = null;
        this.loadSandboxStatus();
      },
      error: (err) => {
        this.errorMessage = $localize`:@@auth.onboarding.sandbox_hidden_fail:Failed to hide sandbox data. Please try again.`;
        this.actionInProgress = null;
      }
    });
  }

  resetSandboxData(): void {
    this.clearMessages();
    this.actionInProgress = 'reset';
    this.registrationService.resetSandboxData(this.companyId).subscribe({
      next: () => {
        this.successMessage = $localize`:@@auth.onboarding.sandbox_reset_ok:Sandbox data has been reset to defaults.`;
        this.actionInProgress = null;
        this.loadSandboxStatus();
      },
      error: () => {
        this.errorMessage = $localize`:@@auth.onboarding.sandbox_reset_fail:Failed to reset sandbox data.`;
        this.actionInProgress = null;
      }
    });
  }

  deleteSandboxData(): void {
    const confirmText = $localize`:@@auth.onboarding.remove_confirm:Permanently remove all demo data? This can't be undone.`;
    this.confirms.ask({
      message: confirmText,
      confirm: $localize`:@@auth.onboarding.remove_yes:Remove demo data`,
      danger: true,
    }).subscribe((yes) => {
      if (yes) this.removeSandboxData();
    });
  }

  private removeSandboxData(): void {
    this.clearMessages();
    this.actionInProgress = 'delete';
    this.registrationService.deleteSandboxData(this.companyId).subscribe({
      next: () => {
        this.successMessage = $localize`:@@auth.onboarding.sandbox_removed_ok:Sandbox data removed. Your workspace is now clean for real data.`;
        this.sandboxStatus = { hasSandboxData: false, sandboxPersonCount: 0, sandboxAreaCount: 0, sandboxLocationCount: 0 };
        this.actionInProgress = null;
      },
      error: (err) => {
        // The API plan-gates permanent removal (403); Hide is always available.
        this.errorMessage = err?.status === 403
          ? $localize`:@@auth.onboarding.remove_plan_required:Permanently removing demo data needs a paid plan. You can hide it instead.`
          : $localize`:@@auth.onboarding.sandbox_removed_fail:The demo data wasn't removed. Try again.`;
        this.actionInProgress = null;
      }
    });
  }

  goToDashboard(next = '/dashboard'): void {
    void this.router.navigateByUrl(next);
  }

  private clearMessages(): void {
    this.successMessage = '';
    this.errorMessage = '';
  }
}
