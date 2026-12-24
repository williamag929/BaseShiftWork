import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import { Component, OnInit, inject } from '@angular/core';
import { LastAdminError } from 'src/app/core/errors/last-admin.error';
import { Router } from '@angular/router';
import { ToastrService } from 'ngx-toastr';
import { Company } from 'src/app/core/models/company.model';
import { People } from 'src/app/core/models/people.model';
import { CompanyService } from 'src/app/core/services/company.service';
import { PeopleService } from 'src/app/core/services/people.service';
import { CompanyUsersService } from 'src/app/core/services/company-users.service';
import { CompanyUser } from 'src/app/core/models/company-user.model';
import { CommonModule } from '@angular/common';

@Component({
  selector: 'app-manage-companies',
  templateUrl: './manage-companies.component.html',
  styleUrls: ['./manage-companies.component.scss'],
  standalone: true,
  imports: [CommonModule]
})
export class ManageCompaniesComponent implements OnInit {
  private readonly confirms = inject(ConfirmService);
  companies: Company[] = [];
  selectedCompany: Company | null = null;

  // "In Company" — raw CompanyUser records from the API
  companyMembers: CompanyUser[] = [];
  // "Available" — people from the selected company not yet in companyMembers
  availablePeople: People[] = [];

  isLoading = false;
  isLoadingUsers = false;
  togglingId: string | null = null;

  constructor(
    private companyService: CompanyService,
    private peopleService: PeopleService,
    private companyUsersService: CompanyUsersService,
    private router: Router,
    private toastr: ToastrService
  ) {}

  ngOnInit(): void {
    this.loadCompanies();
  }

  loadCompanies(): void {
    this.isLoading = true;
    this.companyService.getCompanies().subscribe({
      next: (data: any) => {
        this.companies = data;
        this.isLoading = false;
      },
      error: (err: any) => {
        this.toastr.error($localize`:@@companies.load_failed:The companies couldn't be loaded. Try again.`);
        console.error(err);
        this.isLoading = false;
      }
    });
  }

  selectCompany(company: Company): void {
    this.selectedCompany = company;
    this.companyMembers = [];
    this.availablePeople = [];
    this.loadUsersForCompany(company.companyId);
  }

  loadUsersForCompany(companyId: string): void {
    this.isLoadingUsers = true;

    // Load CompanyUsers and People for the selected company in parallel
    this.companyUsersService.getCompanyUsers(companyId).subscribe({
      next: (members: CompanyUser[]) => {
        this.companyMembers = members;

        // Load people for this specific company to build the "available" list
        this.peopleService.getPeople(companyId).subscribe({
          next: (people: People[]) => {
            const memberEmails = new Set(
              members.map(m => (m.email || '').toLowerCase())
            );
            this.availablePeople = people.filter(
              p => !memberEmails.has((p.email || '').toLowerCase())
            );
            this.isLoadingUsers = false;
          },
          error: (err: any) => {
            console.error('Failed to load people for company.', err);
            this.isLoadingUsers = false;
          }
        });
      },
      error: (err: any) => {
        this.toastr.error($localize`:@@admin.users_load_failed:The users couldn't be loaded. Try again.`);
        console.error(err);
        this.isLoadingUsers = false;
      }
    });
  }

  addUserToCompany(person: People): void {
    if (!this.selectedCompany) return;

    const newMember: CompanyUser = {
      companyUserId: '',
      companyId: this.selectedCompany.companyId,
      uid: `invite_${Date.now().toString(36)}`,
      email: person.email,
      displayName: person.name,
      photoURL: '',
      emailVerified: false,
      isActive: true,
      createdAt: new Date(),
      updatedAt: new Date()
    };

    this.companyUsersService.createCompanyUser(this.selectedCompany.companyId, newMember).subscribe({
      next: () => {
        this.toastr.success($localize`:@@companies.user_added:${person.name}:name: was added to ${this.selectedCompany?.name}:company:.`);
        this.loadUsersForCompany(this.selectedCompany!.companyId);
      },
      error: (err: any) => {
        this.toastr.error($localize`:@@companies.add_failed:The user wasn't added. Try again.`);
        console.error(err);
      }
    });
  }

  removeUserFromCompany(member: CompanyUser): void {
    if (!this.selectedCompany) return;

    this.companyUsersService.deleteCompanyUser(this.selectedCompany.companyId, member.companyUserId).subscribe({
      next: () => {
        this.toastr.success($localize`:@@companies.user_removed:${member.displayName || member.email}:name: was removed from ${this.selectedCompany?.name}:company:.`);
        this.loadUsersForCompany(this.selectedCompany!.companyId);
      },
      error: (err: any) => {
        this.toastr.error(err instanceof LastAdminError ? err.message : $localize`:@@companies.remove_failed:The user wasn't removed. Try again.`);
        console.error(err);
      }
    });
  }

  toggleActive(member: CompanyUser): void {
    if (!this.selectedCompany) return;
    this.togglingId = member.companyUserId;
    const newStatus = !member.isActive;
    this.companyUsersService.setCompanyUserActive(this.selectedCompany.companyId, member.companyUserId, newStatus).subscribe({
      next: (updated) => {
        member.isActive = updated.isActive;
        this.toastr.success($localize`:@@admin.user_status_saved:Access updated for ${member.displayName || member.email}:email:.`);
        this.togglingId = null;
      },
      error: (err: any) => {
        this.toastr.error(err instanceof LastAdminError ? err.message : $localize`:@@admin.user_status_failed:The access wasn't changed. Try again.`);
        console.error(err);
        this.togglingId = null;
      }
    });
  }

  createCompany(): void {
    this.router.navigate(['/admin/company/new']);
  }

  editCompany(company: Company): void {
    this.router.navigate(['/admin/company/edit', company.companyId]);
  }

  deleteCompany(company: Company): void {
    this.confirms.ask({
      message: $localize`:@@companies.delete_confirm:Delete the company ${company.name}:name:?`,
      confirm: $localize`:@@companies.delete_yes:Delete company`,
      danger: true,
    }).subscribe((yes) => {
      if (yes) this.removeCompany(company);
    });
  }

  private removeCompany(company: Company): void {
      this.companyService.deleteCompany(company.companyId).subscribe({
        next: () => {
          this.toastr.success($localize`:@@companies.deleted:Company deleted.`);
          this.loadCompanies();
          if (this.selectedCompany?.companyId === company.companyId) {
            this.selectedCompany = null;
            this.companyMembers = [];
            this.availablePeople = [];
          }
        },
        error: (err: any) => {
          this.toastr.error($localize`:@@companies.delete_failed:The company wasn't deleted. Try again.`);
          console.error(err);
        }
      });
  }
}
