import { Component, OnInit } from '@angular/core';
import { LastAdminError } from 'src/app/core/errors/last-admin.error';
import { Store } from '@ngrx/store';
import { ToastrService } from 'ngx-toastr';
import { CompanyUser } from 'src/app/core/models/company-user.model';
import { Company } from 'src/app/core/models/company.model';
import { CompanyUsersService } from 'src/app/core/services/company-users.service';
import { selectCompanies } from 'src/app/store/company/company.selectors';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { AppState } from 'src/app/store/app.state';
import { loadCompanies } from 'src/app/store/company/company.actions';

@Component({
  selector: 'app-company-users-admin',
  templateUrl: './company-users-admin.component.html',
  styleUrls: ['./company-users-admin.component.css'],
  standalone: false
})
export class CompanyUsersAdminComponent implements OnInit {
  readonly activateLabel = $localize`:@@admin.activate:Activate`;
  readonly deactivateLabel = $localize`:@@admin.deactivate:Deactivate`;

  companies: Company[] = [];
  selectedCompanyId = '';
  companyUsers: CompanyUser[] = [];
  loading = false;
  togglingId: string | null = null;

  constructor(
    private companyUsersService: CompanyUsersService,
    private store: Store<AppState>,
    private toastr: ToastrService
  ) {}

  ngOnInit(): void {
    this.store.dispatch(loadCompanies());
    this.store.select(selectCompanies).subscribe(companies => {
      this.companies = companies || [];
      // Auto-select active company
      if (!this.selectedCompanyId && this.companies.length > 0) {
        this.store.select(selectActiveCompany).subscribe(active => {
          if (active && !this.selectedCompanyId) {
            this.selectedCompanyId = active.companyId;
            this.loadUsers();
          } else if (!this.selectedCompanyId && this.companies.length > 0) {
            this.selectedCompanyId = this.companies[0].companyId;
            this.loadUsers();
          }
        }).unsubscribe();
      }
    });
  }

  onCompanyChange(): void {
    this.loadUsers();
  }

  loadUsers(): void {
    if (!this.selectedCompanyId) return;
    this.loading = true;
    this.companyUsersService.getCompanyUsers(this.selectedCompanyId).subscribe({
      next: (users) => {
        this.companyUsers = users;
        this.loading = false;
      },
      error: () => {
        this.toastr.error($localize`:@@admin.users_load_failed:The users couldn't be loaded. Try again.`);
        this.loading = false;
      }
    });
  }

  toggleActive(user: CompanyUser): void {
    this.togglingId = user.companyUserId;
    const newStatus = !user.isActive;
    this.companyUsersService.setCompanyUserActive(this.selectedCompanyId, user.companyUserId, newStatus).subscribe({
      next: (updated) => {
        user.isActive = updated.isActive;
        this.toastr.success($localize`:@@admin.user_status_saved:Access updated for ${user.email}:email:.`);
        this.togglingId = null;
      },
      error: (err) => {
        this.toastr.error(err instanceof LastAdminError ? err.message : $localize`:@@admin.user_status_failed:The access wasn't changed. Try again.`);
        this.togglingId = null;
      }
    });
  }
}
