import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideMockStore } from '@ngrx/store/testing';
import { ToastrService } from 'ngx-toastr';
import { of } from 'rxjs';
import { LocationService } from 'src/app/core/services/location.service';
import { SiteAccess, SiteAccessService } from 'src/app/core/services/site-access.service';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { SiteAccessComponent } from './site-access.component';

describe('SiteAccessComponent', () => {
  const person = (over: Partial<SiteAccess> = {}): SiteAccess => ({
    uid: 'u1', name: 'Fran', email: 'f@example.test', roles: ['Foreman'], limited: true, siteIds: [], suggestedSiteIds: [2], ...over,
  });
  let api: jasmine.SpyObj<SiteAccessService>;

  function create(people: SiteAccess[]) {
    api = jasmine.createSpyObj<SiteAccessService>('SiteAccessService', ['list', 'save']);
    api.list.and.returnValue(of(people));
    api.save.and.returnValue(of({}));
    TestBed.configureTestingModule({
      imports: [SiteAccessComponent],
      providers: [
        provideRouter([]),
        { provide: SiteAccessService, useValue: api },
        { provide: LocationService, useValue: { getLocations: () => of([{ locationId: 1, name: 'Yard' }, { locationId: 2, name: 'Tower' }]) } },
        { provide: ToastrService, useValue: jasmine.createSpyObj('ToastrService', ['error', 'success']) },
        provideMockStore({ selectors: [{ selector: selectActiveCompany, value: { companyId: 'co-1' } }] }),
      ],
    });
    const fixture = TestBed.createComponent(SiteAccessComponent);
    fixture.detectChanges();
    return fixture;
  }

  const text = (fixture: { nativeElement: HTMLElement }) => fixture.nativeElement.textContent ?? '';

  it('says how long somebody stays visible after their last shift', () => {
    expect(text(create([person()]))).toContain('People stay visible for 90 days after their last shift at one of these sites.');
  });

  it('proposes the sites the person works at and saves only when told', () => {
    const fixture = create([person()]);
    expect(text(fixture)).toContain('Tower');
    expect(text(fixture)).toContain('No sites yet');
    expect(api.save).not.toHaveBeenCalled();

    fixture.componentInstance.accept(fixture.componentInstance.people[0]);
    fixture.detectChanges();

    expect(api.save).toHaveBeenCalledWith('co-1', 'u1', [2]);
    expect(text(fixture)).toContain('Nothing to propose');
  });

  it('by hand replaces the sites with what is ticked', () => {
    const fixture = create([person({ siteIds: [2] })]);
    const component = fixture.componentInstance;
    component.mode = 'manual';
    const fran = component.people[0];
    expect(component.changed(fran)).toBeFalse();

    component.toggle(fran, 1, true);
    component.toggle(fran, 2, false);
    component.savePicked(fran);

    expect(api.save).toHaveBeenCalledWith('co-1', 'u1', [1]);
  });

  it('says how to limit somebody when nobody is', () => {
    const fixture = create([person({ limited: false, name: 'Boss' })]);
    expect(text(fixture)).toContain('Nobody is limited');
    expect(text(fixture)).toContain('Boss');
  });
});
