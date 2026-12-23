import { CommonModule } from '@angular/common';
import { Component, OnDestroy, OnInit } from '@angular/core';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { RouterModule } from '@angular/router';
import { Store } from '@ngrx/store';
import { ToastrService } from 'ngx-toastr';
import { Subscription, distinctUntilChanged, filter, forkJoin, map } from 'rxjs';
import { LocationService } from 'src/app/core/services/location.service';
import { SiteAccess, SiteAccessService } from 'src/app/core/services/site-access.service';
import { LzButtonDirective, LzPageHeaderComponent } from 'src/app/shared/ui';
import { AppState } from 'src/app/store/app.state';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';

interface Site {
  id: number;
  name: string;
}

@Component({
  selector: 'app-site-access',
  standalone: true,
  imports: [CommonModule, RouterModule, MatButtonToggleModule, MatCheckboxModule, LzButtonDirective, LzPageHeaderComponent],
  templateUrl: './site-access.component.html',
  styleUrls: ['./site-access.component.css'],
})
export class SiteAccessComponent implements OnInit, OnDestroy {
  readonly title = $localize`:@@siteAccess.title:Sites per person`;
  readonly subtitle = $localize`:@@siteAccess.subtitle:Who works with which sites`;

  mode: 'assistant' | 'manual' = 'assistant';
  loading = true;
  failed = false;
  saving: string | null = null;
  people: SiteAccess[] = [];
  sites: Site[] = [];
  /** What is ticked by hand and not saved yet, by person. */
  picked: Record<string, Set<number>> = {};

  private companyId = '';
  private subscription = new Subscription();

  constructor(
    private api: SiteAccessService,
    private locations: LocationService,
    private store: Store<AppState>,
    private toastr: ToastrService
  ) {}

  ngOnInit(): void {
    this.subscription = this.store.select(selectActiveCompany).pipe(
      map((company: any) => company?.companyId as string | undefined),
      filter((id): id is string => !!id),
      distinctUntilChanged()
    ).subscribe(id => {
      this.companyId = id;
      this.load();
    });
  }

  ngOnDestroy(): void {
    this.subscription.unsubscribe();
  }

  load(): void {
    const companyId = this.companyId;
    this.loading = true;
    this.failed = false;
    forkJoin({ people: this.api.list(companyId), sites: this.locations.getLocations(companyId) }).subscribe({
      next: ({ people, sites }) => {
        if (companyId !== this.companyId) return;
        this.people = people;
        this.sites = sites.map(s => ({ id: s.locationId, name: s.name }));
        this.picked = Object.fromEntries(people.map(p => [p.uid, new Set(p.siteIds)]));
        this.loading = false;
      },
      error: () => {
        this.loading = false;
        this.failed = true;
      },
    });
  }

  get limited(): SiteAccess[] {
    return this.people.filter(p => p.limited);
  }

  get whole(): SiteAccess[] {
    return this.people.filter(p => !p.limited);
  }

  names(ids: number[]): string {
    return this.sites.filter(s => ids.includes(s.id)).map(s => s.name).join(', ');
  }

  /** Sites the person works at and has not been given. */
  missing(person: SiteAccess): number[] {
    return person.suggestedSiteIds.filter(id => !person.siteIds.includes(id) && this.sites.some(s => s.id === id));
  }

  accept(person: SiteAccess): void {
    this.save(person, [...person.siteIds, ...this.missing(person)]);
  }

  toggle(person: SiteAccess, site: number, on: boolean): void {
    if (on) this.picked[person.uid].add(site);
    else this.picked[person.uid].delete(site);
  }

  changed(person: SiteAccess): boolean {
    const now = this.picked[person.uid];
    return now.size !== person.siteIds.length || person.siteIds.some(id => !now.has(id));
  }

  savePicked(person: SiteAccess): void {
    this.save(person, [...this.picked[person.uid]]);
  }

  private save(person: SiteAccess, siteIds: number[]): void {
    this.saving = person.uid;
    this.api.save(this.companyId, person.uid, siteIds).subscribe({
      next: () => {
        this.saving = null;
        person.siteIds = [...siteIds].sort((a, b) => a - b);
        this.picked[person.uid] = new Set(siteIds);
        this.toastr.success($localize`:@@siteAccess.saved:Sites saved.`);
      },
      error: () => {
        this.saving = null;
        this.toastr.error($localize`:@@siteAccess.notSaved:The sites could not be saved. Try again.`);
      },
    });
  }
}
