import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import '@angular/localize/init';
import { TestBed } from '@angular/core/testing';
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
