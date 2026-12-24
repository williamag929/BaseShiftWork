import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { environment } from 'src/environments/environment';
import { PayrollExportService } from './payroll-export.service';

describe('PayrollExportService', () => {
  let service: PayrollExportService;
  let http: HttpTestingController;
  const base = `${environment.apiUrl}/companies/c1/payroll-export`;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(PayrollExportService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('asks for the preview and the file with the same choice', () => {
    const query = { from: '2027-01-04', to: '2027-01-17', shape: 'totals' as const, locationId: null };
    service.preview('c1', query).subscribe();
    service.file('c1', { ...query, locationId: 3 }, 'AB12').subscribe();

    const preview = http.expectOne(r => r.url === base);
    expect(preview.request.params.toString()).toBe('from=2027-01-04&to=2027-01-17&shape=totals');
    preview.flush({});
    const file = http.expectOne(r => r.url === `${base}/file`);
    expect(file.request.params.toString()).toBe('from=2027-01-04&to=2027-01-17&shape=totals&locationId=3&fingerprint=AB12');
    expect(file.request.responseType).toBe('blob');
    file.flush(new Blob());
  });
});
