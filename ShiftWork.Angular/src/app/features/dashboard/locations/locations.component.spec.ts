import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import '@angular/localize/init';
import { TestBed } from '@angular/core/testing';
import { FormBuilder } from '@angular/forms';
import { NO_ERRORS_SCHEMA } from '@angular/core';
import { of } from 'rxjs';
import { LocationsComponent } from './locations.component';

describe('LocationsComponent NFC tag', () => {
  const service = jasmine.createSpyObj('LocationService', ['ensureNfcTag', 'regenerateNfcTag']);
  const toastr = jasmine.createSpyObj('ToastrService', ['success', 'error']);
  const component = (nfcTagKey: string | null) => {
    service.ensureNfcTag.calls.reset();
    service.regenerateNfcTag.calls.reset();
    service.ensureNfcTag.and.returnValue(of({ nfcTagKey: 'there' }));
    service.regenerateNfcTag.and.returnValue(of({ nfcTagKey: 'new' }));
    const it = TestBed.runInInjectionContext(() => new LocationsComponent(service, {} as any, {} as any, toastr, { select: () => of(null) } as any, {} as any, {} as any));
    it.activeCompany = { companyId: '1' };
    it.selectedLocation = { locationId: 2, nfcTagKey } as any;
    return it;
  };

  // The page may be old: another phone may have made the tag and already written it.
  it('never replaces a tag the page does not know about', () => {
    const page = component(null);
    page.regenerateNfcTag();
    expect(service.ensureNfcTag).toHaveBeenCalledWith('1', 2);
    expect(service.regenerateNfcTag).not.toHaveBeenCalled();
    expect(page.selectedLocation?.nfcTagKey).toBe('there');
  });

  it('replaces the tag only after the manager confirms', () => {
    spyOn(TestBed.inject(ConfirmService), 'ask').and.returnValue(of(true));
    component('old').regenerateNfcTag();
    expect(service.regenerateNfcTag).toHaveBeenCalledWith('1', 2);
    expect(service.ensureNfcTag).not.toHaveBeenCalled();
  });
});

describe('LocationsComponent without a point on the map', () => {
  const service = jasmine.createSpyObj('LocationService', ['createLocation', 'updateLocation', 'getLocations']);
  const toastr = jasmine.createSpyObj('ToastrService', ['success', 'error']);
  const form = () => {
    const it = TestBed.runInInjectionContext(() => new LocationsComponent(service, {} as any, new FormBuilder(), toastr, { select: () => of(null) } as any, {} as any, {} as any));
    spyOn<any>(it, 'setCurrentLocation');
    it.ngOnInit();
    it.activeCompany = { companyId: '1' };
    it.locations = [];
    return it;
  };
  const fill = (it: LocationsComponent, point: object) => it.locationForm.patchValue({ name: 'Yard', address: '1 Main St', timezone: 'America/New_York', ...point });

  beforeEach(() => {
    service.createLocation.calls.reset();
    service.createLocation.and.returnValue(of({ locationId: 9 }));
    service.updateLocation.calls.reset();
    service.updateLocation.and.returnValue(of({ locationId: 2 }));
  });

  it('saves a site with both fields empty, with no point', () => {
    const page = form();
    fill(page, {});
    page.saveLocation();
    expect(service.createLocation.calls.mostRecent()?.args[1].geoCoordinates).toBeNull();
  });

  it('edits a site that has no point', () => {
    const page = form();
    page.editLocation({ locationId: 2, name: 'Yard', address: '1 Main St', timezone: 'America/New_York', geoCoordinates: null, status: 'Active', ratioMax: 100 } as any);
    expect(page.locationForm.valid).toBeTrue();
    page.saveLocation();
    expect(service.updateLocation.calls.mostRecent()?.args[2].geoCoordinates).toBeNull();
  });

  it('refuses one coordinate without the other, and says so', () => {
    const page = form();
    fill(page, { latitude: 25.7, longitude: null });
    expect(page.locationForm.hasError('halfPoint')).toBeTrue();
    page.saveLocation();
    expect(service.createLocation).not.toHaveBeenCalled();
    fill(page, { latitude: null, longitude: -80.1 });
    expect(page.locationForm.hasError('halfPoint')).toBeTrue();
  });

  it('keeps a point at zero', () => {
    const page = form();
    fill(page, { latitude: 0, longitude: 0 });
    page.saveLocation();
    expect(service.createLocation.calls.mostRecent()?.args[1].geoCoordinates).toEqual({ latitude: 0, longitude: 0 });
  });
});
