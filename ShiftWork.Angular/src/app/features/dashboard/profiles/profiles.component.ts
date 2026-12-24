import { Component, OnInit } from '@angular/core';
import { FormGroup, FormBuilder, Validators, FormControl } from '@angular/forms';
import { Observable, forkJoin } from 'rxjs';
import { Store } from '@ngrx/store';
import { ToastrService } from 'ngx-toastr';
import { AppState } from 'src/app/store/app.state';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { Role } from 'src/app/core/models/role.model';
import { RoleService } from 'src/app/core/services/role.service';
import { PeopleService } from 'src/app/core/services/people.service';
import { People } from 'src/app/core/models/people.model';
import { CompanyUserProfileService } from 'src/app/core/services/company-user-profile.service';
import { AssignRoleToPersonRequest } from 'src/app/core/models/company-user-profile.model';
import { Router } from '@angular/router';
import { ALL_SITES } from 'src/app/core/services/site-access.service';

const ANSWER_OFFERS = 'shift-offers.respond';

@Component({
  selector: 'app-profiles',
  templateUrl: './profiles.component.html',
  styleUrls: ['./profiles.component.css'],
  standalone: false
})

export class ProfilesComponent implements OnInit {
  roles: Role[] = [];
  roleForm!: FormGroup;
  selectedRole: Role | null = null;
  activeCompany$: Observable<any>;
  activeCompany: any;
  loading = false;
  error: any = null;

  assignPanelOpen = false;
  assignPanelRole: Role | null = null;
  people: People[] = [];
  assignedUserIds: number[] = [];

  availablePermissions: { [key: string]: string[] } = {
    'People':               ['people.read', 'people.create', 'people.update', 'people.delete'],
    'Schedules':            ['schedules.read', 'schedules.create', 'schedules.update', 'schedules.delete'],
    'Schedule Shifts':      ['schedule-shifts.read', 'schedule-shifts.create', 'schedule-shifts.update', 'schedule-shifts.delete'],
    'Shift Events':         ['shift-events.read', 'shift-events.create', 'shift-events.update', 'shift-events.delete'],
    'Crews':                ['crews.read', 'crews.create', 'crews.update', 'crews.delete', 'crews.assign'],
    'Locations':            ['locations.read', 'locations.create', 'locations.update', 'locations.delete'],
    'Areas':                ['areas.read', 'areas.create', 'areas.update', 'areas.delete'],
    'Tasks':                ['tasks.read', 'tasks.create', 'tasks.update', 'tasks.delete'],
    'Roles':                ['roles.read', 'roles.create', 'roles.update', 'roles.delete', 'roles.permissions.update'],
    'Permissions':          ['permissions.read'],
    'Company Users':        ['company-users.read', 'company-users.update', 'company-users.roles.update', 'company-users.profile.update'],
    'Time Off':             ['timeoff-requests.read', 'timeoff-requests.create', 'timeoff-requests.approve', 'timeoff-requests.delete'],
    'PTO':                  ['pto.read', 'pto.update'],
    'Replacement Requests': ['replacement-requests.read', 'replacement-requests.create', 'replacement-requests.update', 'replacement-requests.delete'],
    'Shift Offers':         ['shift-offers.respond'],
    'Shift Summaries':      ['schedule-shift-summaries.read', 'shift-summary-approvals.update'],
    'Company Settings':     ['company-settings.read', 'company-settings.update'],
    'Audit History':        ['audit-history.read'],
    'Kiosk':                ['kiosk.admin', 'kiosk.devices.manage'],
    'Bulletins':            ['bulletins.read', 'bulletins.create', 'bulletins.delete', 'bulletins.track-reads'],
    'Daily Reports':        ['reports.read', 'reports.submit', 'reports.approve', 'reports.export'],
    'Documents':            ['documents.read', 'documents.upload', 'documents.delete', 'documents.manage'],
    'Credentials':          ['credentials.read', 'credentials.create', 'credentials.update', 'credentials.delete', 'credentials.track'],
    'Safety':               ['safety.read', 'safety.create', 'safety.delete', 'safety.acknowledge', 'safety.track'],
  };
  /** Shown on its own, with what turning it off does, not among the actions. */
  readonly allSites = ALL_SITES;
  // Helper for iterating over object keys in the template
  objectKeys = Object.keys;

  constructor(
    private roleService: RoleService,
    private peopleService: PeopleService,
    private profileService: CompanyUserProfileService,
    private fb: FormBuilder,
    private toastr: ToastrService,
    private store: Store<AppState>,
    private router: Router
  ) {
    this.activeCompany$ = this.store.select(selectActiveCompany);
  }



  openAssignPanel(role: Role) {
    if (!this.activeCompany?.companyId) return;

    this.assignPanelRole = role;
    this.assignedUserIds = [];
    this.people = [];

    forkJoin({
      people: this.peopleService.getPeople(this.activeCompany.companyId, 1, 1000, ''),
      profiles: this.profileService.getRoleProfiles(this.activeCompany.companyId, role.roleId)
    }).subscribe({
      next: ({ people, profiles }) => {
        this.people = people;
        this.assignedUserIds = profiles
          .filter(p => p.isActive && p.personId)
          .map(p => p.personId!);
        this.assignPanelOpen = true;
      },
      error: () => this.toastr.error($localize`:@@roles.assign_load_failed:The assignments couldn't be loaded. Try again.`)
    });
  }

  closeAssignPanel() {
    this.assignPanelOpen = false;
    this.assignPanelRole = null;
    this.assignedUserIds = [];
  }


  saveAssignments(userIds: number[]) {
    if (!this.assignPanelRole || !this.activeCompany?.companyId) {
      this.toastr.error($localize`:@@roles.assign_failed:The roles weren't saved. Try again.`);
      return;
    }

    const roleId = this.assignPanelRole.roleId;
    const companyId = this.activeCompany.companyId;

    // Determine which users to add and which to remove
    const usersToAdd = userIds.filter(id => !this.assignedUserIds.includes(id));
    const usersToRemove = this.assignedUserIds.filter(id => !userIds.includes(id));

    const requests: Observable<any>[] = [];

    // Create assignment requests for new users
    usersToAdd.forEach(personId => {
      const request: AssignRoleToPersonRequest = {
        personId,
        roleId
      };
      requests.push(this.profileService.assignRoleToPerson(companyId, request));
    });

    // For users to remove, we need to get their profile IDs first
    if (usersToRemove.length > 0) {
      this.profileService.getRoleProfiles(companyId, roleId).subscribe(
        (profiles) => {
          profiles
            .filter(p => p.personId && usersToRemove.includes(p.personId))
            .forEach(profile => {
              requests.push(this.profileService.removeRoleAssignment(companyId, profile.profileId));
            });

          // Execute all requests
          this.executeAssignmentRequests(requests);
        },
        (error) => {
          console.error('Error loading profiles for removal:', error);
          this.toastr.error($localize`:@@roles.assign_failed:The roles weren't saved. Try again.`);
        }
      );
    } else {
      // No removals, just execute additions
      this.executeAssignmentRequests(requests);
    }
  }

  private executeAssignmentRequests(requests: Observable<any>[]) {
    if (requests.length === 0) {
      this.toastr.info($localize`:@@roles.no_changes:There are no changes to save.`);
      this.closeAssignPanel();
      return;
    }

    forkJoin(requests).subscribe(
      () => {
        this.toastr.success($localize`:@@roles.assigned:Roles saved.`);
        this.closeAssignPanel();
      },
      (error) => {
        console.error('Error saving assignments:', error);
        this.toastr.error($localize`:@@roles.assign_failed:The roles weren't saved. Try again.`);
        this.closeAssignPanel();
      }
    );
  }

    ngOnInit(): void {
      this.activeCompany$.subscribe((company: any) => {
        if (company) {
          this.activeCompany = company;
          this.loading = true;
          this.roleService.getRoles(company.companyId).subscribe(          
            (roles: Role[]) => {
              this.roles = roles;
              this.loading = false;
              console.log('Roles fetched:', this.roles);
            },
            (error: any) => {
              this.error = error;
              this.loading = false;
            }
          );
          // Fetch people for assignment panel
          this.peopleService.getPeople(company.companyId, 1, 1000, '').subscribe(
            (people: People[]) => {
              this.people = people;
            },
            (error: any) => {
              // Optionally handle error
            }
          );
        }
      });

      const permissionsGroup = this.fb.group({});
      for (const component of this.objectKeys(this.availablePermissions)) {
        for (const permKey of this.availablePermissions[component]) {
          permissionsGroup.addControl(permKey, new FormControl(false));
        }
      }
      // A new role works with every site until somebody says otherwise.
      permissionsGroup.addControl(ALL_SITES, new FormControl(true));
      // Nor does it keep people from answering a shift offered to them.
      permissionsGroup.setControl(ANSWER_OFFERS, new FormControl(true));

      this.roleForm = this.fb.group({
        name: ['', Validators.required],
        description: ['', Validators.required],
        status: ['Active', Validators.required],
        permissions: permissionsGroup,
      });
    }

  editRole(role: Role): void {
    this.selectedRole = role;
    console.log('Editing role:', role);
    this.roleForm.patchValue({
      name: role.name,
      description: role.description,
      status: role.status,
    });

    const permissionsGroup = this.roleForm.get('permissions') as FormGroup;
    permissionsGroup.reset(); // Set all to false first
    if (role.permissions) {
      for (const permission of role.permissions) {
        // When form control names contain dots, you must access them via the `controls`
        // object rather than the `get()` method, which interprets dots as path separators.
        const control = permissionsGroup.controls[permission];
        if (control) {
          control.setValue(true);
        }
      }
    }
  }

  cancelEdit(): void {
    this.selectedRole = null;
    this.roleForm.reset({
      name: '',
      description: '',
      status: 'Active',
      permissions: { [ALL_SITES]: true, [ANSWER_OFFERS]: true },
    });
  }

  get limitsSites(): boolean {
    return !(this.roleForm.get('permissions') as FormGroup).controls[ALL_SITES].value;
  }

  saveRole(): void {
    if (!this.roleForm.valid) {
      return;
    }

    const formValue = this.roleForm.value;
    const selectedPermissions = Object.keys(formValue.permissions)
      .filter(p => formValue.permissions[p]);

    // Turning the limit on is only half of it: the sites are asked for next.
    const newlyLimited = !selectedPermissions.includes(ALL_SITES)
      && (!this.selectedRole || !!this.selectedRole.permissions?.includes(ALL_SITES));
    const askForSites = () => {
      if (newlyLimited) this.router.navigate(['/dashboard/site-access']);
    };

    if (this.selectedRole) {
      const updatedRole: Role = {
        ...this.selectedRole,
        ...formValue,
        permissions: selectedPermissions,
        knowsAllSites: true,
      };
      this.roleService.updateRole(this.activeCompany.companyId, updatedRole.roleId, updatedRole).subscribe(
        (result) => {
          const index = this.roles.findIndex(r => r.roleId === result.roleId);
          if (index > -1) {
            this.roles[index] = result;
          }
          this.toastr.success($localize`:@@roles.saved:Role saved.`);
          this.cancelEdit();
          askForSites();
        },
        () => this.toastr.error($localize`:@@roles.save_failed:The role wasn't saved. Try again.`)
      );
    } else {
      const newRole: Role = {
        name: formValue.name,
        description: formValue.description,
        status: formValue.status,
        permissions: selectedPermissions,
        companyId: this.activeCompany.companyId,
        roleId: 0,
        knowsAllSites: true,
        knowsShiftOffers: true,
      };
      this.roleService.createRole(this.activeCompany.companyId, newRole).subscribe({
        next: (role: Role) => {
          this.roles.push(role);
          this.cancelEdit();
          this.toastr.success($localize`:@@roles.created:Role created.`);
          askForSites();
        },
        error: () => this.toastr.error($localize`:@@roles.create_failed:The role wasn't created. Try again.`),
      });
    }
  }

  getInitials(name: string): string {
    if (!name) return '??';
    const parts = name.trim().split(/\s+/);
    if (parts.length >= 2) {
      return (parts[0][0] + parts[parts.length - 1][0]).toUpperCase();
    }
    return name.substring(0, 2).toUpperCase();
  }

  /** Convert an API permission key like 'crews.assign' → 'Assign' */
  private readonly actionLabels: Record<string, string> = {
    'track': $localize`:@@perm.action_track:Follow up`,
    'read': $localize`:@@perm.action_read:View`,
    'create': $localize`:@@perm.action_create:Create`,
    'update': $localize`:@@perm.action_update:Change`,
    'delete': $localize`:@@perm.action_delete:Delete`,
    'approve': $localize`:@@perm.action_approve:Approve`,
    'assign': $localize`:@@perm.action_assign:Assign`,
    'respond': $localize`:@@perm.action_respond:Respond`,
    'admin': $localize`:@@perm.action_admin:Manage`,
    'manage': $localize`:@@perm.action_manage:Manage`,
    'track-reads': $localize`:@@perm.action_track_reads:See who read`,
    'acknowledge': $localize`:@@perm.action_acknowledge:Confirm reading`,
    'upload': $localize`:@@perm.action_upload:Upload`,
    'export': $localize`:@@perm.action_export:Export`,
    'submit': $localize`:@@perm.action_submit:Submit`,
  };

  /** The keys of availablePermissions stay in English: they are looked up by name. */
  private readonly groupLabels: Record<string, string> = {
    'People': $localize`:@@perm.group_people:People`,
    'Schedules': $localize`:@@perm.group_schedules:Schedules`,
    'Schedule Shifts': $localize`:@@perm.group_schedule_shifts:Schedule Shifts`,
    'Shift Events': $localize`:@@perm.group_shift_events:Shift Events`,
    'Crews': $localize`:@@perm.group_crews:Crews`,
    'Locations': $localize`:@@perm.group_locations:Locations`,
    'Areas': $localize`:@@perm.group_areas:Areas`,
    'Tasks': $localize`:@@perm.group_tasks:Tasks`,
    'Roles': $localize`:@@perm.group_roles:Roles`,
    'Permissions': $localize`:@@perm.group_permissions:Permissions`,
    'Company Users': $localize`:@@perm.group_company_users:Company Users`,
    'Time Off': $localize`:@@perm.group_time_off:Time Off`,
    'PTO': $localize`:@@perm.group_pto:PTO`,
    'Replacement Requests': $localize`:@@perm.group_replacement_requests:Replacement Requests`,
    'Shift Offers': $localize`:@@perm.group_shift_offers:Shift Offers`,
    'Shift Summaries': $localize`:@@perm.group_shift_summaries:Shift Summaries`,
    'Company Settings': $localize`:@@perm.group_company_settings:Company Settings`,
    'Audit History': $localize`:@@perm.group_audit_history:Audit History`,
    'Kiosk': $localize`:@@perm.group_kiosk:Kiosk`,
    'Bulletins': $localize`:@@perm.group_bulletins:Bulletins`,
    'Daily Reports': $localize`:@@perm.group_daily_reports:Daily Reports`,
    'Documents': $localize`:@@perm.group_documents:Documents`,
    'Credentials': $localize`:@@perm.group_credentials:Credentials`,
    'Safety': $localize`:@@perm.group_safety:Safety`,
  };

  getGroupLabel(group: string): string {
    return this.groupLabels[group] ?? group;
  }

  /** Two keys that would otherwise read the same. */
  private readonly keyLabels: Record<string, string> = {
    'kiosk.admin': $localize`:@@perm.kiosk_admin:Manage kiosk`,
    'kiosk.devices.manage': $localize`:@@perm.kiosk_devices_manage:Manage tablets`,
  };

  getPermissionLabel(key: string): string {
    if (this.keyLabels[key]) return this.keyLabels[key];
    const action = key.split('.').pop() ?? key;
    return this.actionLabels[action] ?? action.charAt(0).toUpperCase() + action.slice(1);
  }

  /** Semantic icon class for a permission action */
  getPermissionIcon(key: string): string {
    const action = key.split('.').pop() ?? '';
    const map: { [k: string]: string } = {
      read: 'fa-eye', create: 'fa-plus', update: 'fa-edit', delete: 'fa-trash',
      approve: 'fa-check', assign: 'fa-link', admin: 'fa-shield-alt',
    };
    return map[action] ?? 'fa-circle';
  }
}
