import { serverProblem } from 'src/app/shared/server-problem';
import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import '@angular/localize/init';
import { Component, OnInit, inject } from '@angular/core';
import { LastAdminError } from 'src/app/core/errors/last-admin.error';
import { FormGroup, FormBuilder, Validators } from '@angular/forms';
import { People } from 'src/app/core/models/people.model';
import { DuplicatePersonError, EmployeeNumberError, InvalidEmailError, PeopleService } from 'src/app/core/services/people.service';
import { InviteService } from 'src/app/core/services/invite.service';
import { ToastrService } from 'ngx-toastr';
import { EMPTY, Observable, from } from 'rxjs';
import { catchError, mergeMap, tap } from 'rxjs/operators';
import { Store } from '@ngrx/store';
import { AppState } from 'src/app/store/app.state';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { Role } from 'src/app/core/models/role.model';
import { RoleService } from 'src/app/core/services/role.service';
import { InviteStatusResponse } from 'src/app/core/models/invite.model';
import { PermissionService } from 'src/app/core/services/permission.service';
import { filter, take } from 'rxjs/operators';
import { PlanLimitPromptService } from 'src/app/core/services/plan-limit-prompt.service';

const INVITE_STATUS_CONCURRENCY = 6;

@Component({
  selector: 'app-people',
  templateUrl: './people.component.html',
  styleUrls: ['./people.component.css'],
  standalone: false
})
export class PeopleComponent implements OnInit {
  private readonly confirms = inject(ConfirmService);
  people: People[] = [];
  personForm!: FormGroup;
  selectedPerson: People | null = null;
  activeCompany$: Observable<any>;
  activeCompany: any;
  roles: Role[] = [];
  loading = false;
  searchTerm = '';
  statusFilter = 'all';
  error: any = null;
  
  // Invite functionality
  showInviteDialog = false;
  selectedRolesForInvite: number[] = [];
  inviteStatuses: Map<number, InviteStatusResponse> = new Map();
  sendingInvite = false;

  get limited(): boolean {
    return this.permissions.limited;
  }

  constructor(
    private peopleService: PeopleService,
    private inviteService: InviteService,
    private roleService: RoleService,
    private fb: FormBuilder,
    private toastr: ToastrService,
    private store: Store<AppState>,
    private planLimitPrompt: PlanLimitPromptService,
    private permissions: PermissionService
  ) {
    this.activeCompany$ = this.store.select(selectActiveCompany);

    this.activeCompany$.subscribe((company: any) => {
      if (company) {
        this.activeCompany = company;
        console.log('Active company set:', this.activeCompany);
      } else {
        console.log('No active company found');
      }
    });
  }

  ngOnInit(): void {
    this.activeCompany$.subscribe((company: any) => {
      if (company) {
        this.activeCompany = company;
        this.loading = true;
        this.peopleService.getPeople(company.companyId, 1, 1000).subscribe(
          people => {
            this.people = people.filter(p => p.companyId === company.companyId);
            this.loading = false;
            // Load invite statuses after people are loaded
            this.loadInviteStatuses();
          },
          error => {
            this.error = error;
            this.loading = false;
          }
        );
        // Roles are only for inviting; wait for the claims before asking for them.
        this.permissions.permissions$.pipe(filter(Boolean), take(1), filter(() => !this.permissions.limited)).subscribe(() =>
          this.roleService.getRoles(company.companyId).subscribe(
            roles => this.roles = roles,
            error => this.error = error));
      }
    });

    this.personForm = this.fb.group({
      name: ['', Validators.required],
      email: ['', [Validators.required, Validators.email]],
      phoneNumber: [''],
      pin: ['', [Validators.minLength(4), Validators.maxLength(4)]],
      address: ['', Validators.required],
      city: ['', Validators.required],
      state: ['', Validators.required],
      externalCode: [''],
      employeeNumber: ['', Validators.maxLength(32)],
      status: ['Active', Validators.required],
      photoUrl: [''],
      photoExempt: [false]
    });
  }

  get filteredPeople(): People[] {
    const term = this.searchTerm.trim().toLowerCase();
    return this.people.filter(p =>
      (this.statusFilter === 'all' || p.status === this.statusFilter) &&
      (!term || p.name.toLowerCase().includes(term) || (p.email || '').toLowerCase().includes(term)));
  }

  editLabel(person: People): string {
    return $localize`:@@people.edit_person:Edit ${person.name}:name:`;
  }

  startNew(): void {
    this.cancelEdit();
    document.getElementById('name')?.focus();
  }

  editPerson(person: People): void {
    this.selectedPerson = person;
    // Patch form with roleIds array only
    this.personForm.patchValue({
      ...person,
      photoExempt: person.photoExempt ?? false,
    });
  }

  cancelEdit(): void {
    this.selectedPerson = null;
    this.personForm.reset({
      name: '',
      email: '',
      phoneNumber: '',
      pin: '',
      address: '',
      city: '',
      state: '',
      externalCode: '',
      employeeNumber: '',
      status: 'Active',
      photoUrl: '',
      photoExempt: false,
    });
  }

  savePerson(): void {
    if (!this.personForm.valid) {
      return;
    }

    if (this.selectedPerson) {
      const updatedPerson: People = {
        ...this.selectedPerson,
        ...this.personForm.value,
        // roleIds removed: permissions now managed via CompanyUserProfiles
      };
      this.peopleService.updatePerson(this.activeCompany.companyId, updatedPerson.personId, updatedPerson).subscribe(
        (result) => {
          const index = this.people.findIndex(p => p.personId === result.personId);
          if (index > -1) {
            this.people[index] = result;
          }
          this.toastr.success($localize`:@@people.saved:Person saved.`);
          this.cancelEdit();
        },
        (err) => { if (!this.explain(err) && !this.planLimitPrompt.handle(err)) this.toastr.error(err instanceof LastAdminError ? err.message : $localize`:@@people.save_failed:The person wasn't saved. Try again.`); }
      );
    } else {
      const newPerson: People = {
        ...this.personForm.value,
        companyId: this.activeCompany.companyId
        // roleIds removed: permissions now managed via CompanyUserProfiles
      };
      this.createPerson(newPerson);
    }
  }

  private createPerson(newPerson: People, allowSharedPhone = false): void {
    this.peopleService.createPerson(newPerson.companyId, newPerson, allowSharedPhone).subscribe({
      next: person => {
        this.people.push(person);
        this.cancelEdit();
        this.toastr.success($localize`:@@people.created:Person added.`);
      },
      error: err => {
        if (err instanceof DuplicatePersonError && err.field === 'phone') {
          this.confirms.ask({
            message: this.sharedPhoneQuestion(newPerson.phoneNumber),
            confirm: $localize`:@@people.add_anyway:Add person`,
          }).subscribe((yes) => {
            if (yes) this.createPerson(newPerson, true);
          });
        } else if (!this.explain(err) && !this.planLimitPrompt.handle(err)) {
          this.toastr.error($localize`:@@people.create_failed:The person wasn't added. Try again.`);
        }
      }
    });
  }

  /** Says why the email was refused; false when the error is something else. */
  private explain(err: unknown): boolean {
    let message = '';
    if (err instanceof InvalidEmailError) {
      message = $localize`:@@people.email_invalid:That email address is not valid.`;
    } else if (err instanceof DuplicatePersonError && err.field === 'email') {
      message = err.inactive
        ? $localize`:@@people.email_inactive:An inactive person has that email. Reactivate them instead.`
        : $localize`:@@people.email_taken:There is already a person with that email.`;
    } else if (err instanceof EmployeeNumberError) {
      message = err.reason === 'taken' && err.inactive
        ? $localize`:@@people.employee_number_inactive:An inactive person has that employee number. Reactivate them, or use another number.`
        : err.reason === 'taken'
        ? $localize`:@@people.employee_number_taken:Somebody else in the company has that employee number.`
        : $localize`:@@people.employee_number_invalid:An employee number has up to 32 characters and cannot start with =, +, - or @.`;
    }
    if (message) this.toastr.error(message);
    return !!message;
  }

  private sharedPhoneQuestion(phone?: string): string {
    // The same rule as the server: no extension, and no 1 in front of a United States number.
    const key = (value?: string) => {
      const digits = (value ?? '').replace(/\s*(?:ext\.?|extensi[oó]n|x|#)\s*\d+\s*$/i, '').replace(/\D/g, '');
      return digits.length === 11 && digits.startsWith('1') ? digits.slice(1) : digits;
    };
    const owner = this.people.find(p => key(p.phoneNumber) === key(phone));
    return owner
      ? $localize`:@@people.phone_shared_named:${owner.name}:name: already has that phone. Add this person anyway?`
      : $localize`:@@people.phone_shared:Another person already has that phone. Add this person anyway?`;
  }

  getInitials(name: string): string {
    return name
      .split(' ')
      .map(word => word[0])
      .join('')
      .toUpperCase()
      .slice(0, 2);
  }

  /**
   * Load invite status for all employees
   */
  loadInviteStatuses(): void {
    if (!this.activeCompany?.companyId) return;

    from(this.people).pipe(
      mergeMap(
        person => this.inviteService.getInviteStatus(this.activeCompany.companyId, person.personId).pipe(
          tap(status => this.inviteStatuses.set(person.personId, status)),
          catchError(error => {
            console.error(`Error loading invite status for person ${person.personId}:`, error);
            return EMPTY;
          })
        ),
        INVITE_STATUS_CONCURRENCY
      )
    ).subscribe();
  }

  /**
   * Get invite status for a person
   */
  getInviteStatus(personId: number): InviteStatusResponse | null {
    return this.inviteStatuses.get(personId) || null;
  }

  /**
   * Open invite dialog to select roles
   */
  openInviteDialog(person: People): void {
    if (!person.email) {
      this.toastr.error($localize`:@@people.invite_needs_email:Add an email first: the invitation goes there.`);
      return;
    }

    this.selectedPerson = person;
    this.selectedRolesForInvite = [];
    this.showInviteDialog = true;
  }

  /**
   * Close invite dialog
   */
  closeInviteDialog(): void {
    this.showInviteDialog = false;
    this.selectedPerson = null;
    this.selectedRolesForInvite = [];
  }

  /**
   * Toggle role selection for invite
   */
  toggleRoleSelection(roleId: number): void {
    const index = this.selectedRolesForInvite.indexOf(roleId);
    if (index > -1) {
      this.selectedRolesForInvite.splice(index, 1);
    } else {
      this.selectedRolesForInvite.push(roleId);
    }
  }

  /**
   * Check if role is selected
   */
  isRoleSelected(roleId: number): boolean {
    return this.selectedRolesForInvite.includes(roleId);
  }

  /**
   * Send app invite to employee
   */
  sendInvite(): void {
    if (!this.selectedPerson || !this.activeCompany?.companyId) {
      return;
    }

    const status = this.getInviteStatus(this.selectedPerson.personId);
    const isPasswordReset = status?.status === 'Active';

    if (!isPasswordReset && this.selectedRolesForInvite.length === 0) {
      this.toastr.warning($localize`:@@people.invite_needs_role:Choose at least one role.`);
      return;
    }

    this.sendingInvite = true;
    this.inviteService.sendInvite(
      this.activeCompany.companyId,
      this.selectedPerson.personId,
      {
        roleIds: this.selectedRolesForInvite
      }
    ).subscribe(
      response => {
        this.sendingInvite = false;
        const msg = isPasswordReset
          ? $localize`:@@people.reset_sent:Password link sent to ${this.selectedPerson?.email}:email:`
          : $localize`:@@people.invite_sent:Invitation sent to ${this.selectedPerson?.email}:email:`;
        this.toastr.success(msg);
        this.closeInviteDialog();
        this.loadInviteStatuses();
      },
      error => {
        this.sendingInvite = false;
        this.toastr.error(serverProblem(error, $localize`:@@people.invite_failed:The invitation wasn't sent. Try again.`));
      }
    );
  }

  /**
   * Get status badge text
   */
  getStatusBadgeText(personId: number): string {
    const status = this.getInviteStatus(personId);
    if (!status) return '';
    
    switch (status.status) {
      case 'Active':
        return $localize`:@@people.badge_access:Has app access`;
      case 'Pending':
        return $localize`:@@people.badge_pending:Invite pending`;
      case 'None':
      default:
        return $localize`:@@people.badge_kiosk:Kiosk only`;
    }
  }

  /**
   * Get status badge class
   */
  getStatusBadgeClass(personId: number): string {
    const status = this.getInviteStatus(personId);
    if (!status) return 'badge-secondary';
    
    switch (status.status) {
      case 'Active':
        return 'badge-success';
      case 'Pending':
        return 'badge-warning';
      case 'None':
      default:
        return 'badge-secondary';
    }
  }

  // getRoleName removed: roles now managed via CompanyUserProfiles

  /**
   * Get the label for the invite button in the edit form
   */
  getInviteActionLabel(personId: number): string {
    const status = this.getInviteStatus(personId);
    switch (status?.status) {
      case 'Active':  return $localize`:@@people.reset_password:Reset app password`;
      case 'Pending': return $localize`:@@people.resend_invite:Resend app invite`;
      default:        return $localize`:@@people.send_invite:Send app invite`;
    }
  }

  /**
   * Get dialog title based on current person's invite status
   */
  getDialogTitle(): string {
    if (!this.selectedPerson) return $localize`:@@people.send_invite:Send app invite`;
    const status = this.getInviteStatus(this.selectedPerson.personId);
    switch (status?.status) {
      case 'Active':  return $localize`:@@people.reset_password:Reset app password`;
      case 'Pending': return $localize`:@@people.resend_invite:Resend app invite`;
      default:        return $localize`:@@people.send_invite:Send app invite`;
    }
  }

  /**
   * Get dialog description based on current person's invite status
   */
  getDialogDescription(): string {
    if (!this.selectedPerson) return '';
    const status = this.getInviteStatus(this.selectedPerson.personId);
    if (status?.status === 'Active') {
      return $localize`:@@people.reset_explain:This employee already has access. The link ends their current password; they get an email to choose a new one.`;
    }
    return $localize`:@@people.invite_explain:Choose the roles. The employee gets an email to create their account and use the app.`;
  }

  /**
   * Get the submit button label inside the dialog
   */
  getDialogSendLabel(): string {
    if (!this.selectedPerson) return $localize`:@@people.send_short:Send invite`;
    const status = this.getInviteStatus(this.selectedPerson.personId);
    switch (status?.status) {
      case 'Active':  return $localize`:@@people.send_reset:Send reset link`;
      case 'Pending': return $localize`:@@people.resend_short:Resend invite`;
      default:        return $localize`:@@people.send_short:Send invite`;
    }
  }

  /**
   * Tooltip for the envelope icon in the people list
   */
  getInviteIconTooltip(personId: number): string {
    const status = this.getInviteStatus(personId);
    switch (status?.status) {
      case 'Active':  return $localize`:@@people.reset_password:Reset app password`;
      case 'Pending': return $localize`:@@people.resend_short:Resend invite`;
      default:        return $localize`:@@people.send_invite:Send app invite`;
    }
  }

  /**
   * Icon class for the inline envelope button in the people list
   */
  getInviteStatusBadgeClass(personId: number): string {
    const status = this.getInviteStatus(personId);
    switch (status?.status) {
      case 'Active':  return 'fa-key';
      case 'Pending': return 'fa-envelope-o';
      default:        return 'fa-envelope';
    }
  }

}
