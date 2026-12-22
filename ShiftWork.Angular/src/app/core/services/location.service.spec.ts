import { TestBed } from '@angular/core/testing';
import { HttpClientTestingModule, HttpTestingController } from '@angular/common/http/testing';
import { LocationService } from './location.service';

describe('LocationService', () => {
  it('reads the time zone the API sends', () => {
    TestBed.configureTestingModule({ imports: [HttpClientTestingModule] });
    let zone: string | undefined;
    TestBed.inject(LocationService).getLocations('77').subscribe(list => {
      zone = list[0].timezone;
      expect(Object.keys(list[0])).not.toContain('timeZone');
    });
    TestBed.inject(HttpTestingController).expectOne(r => r.url.endsWith('/companies/77/locations')).flush([{ locationId: 1, timeZone: 'America/Los_Angeles' }]);
    expect(zone).toBe('America/Los_Angeles');
  });
});
