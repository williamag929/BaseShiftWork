import { NO_ERRORS_SCHEMA } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormsModule, ReactiveFormsModule } from '@angular/forms';
import { provideMockStore } from '@ngrx/store/testing';
import { ToastrService } from 'ngx-toastr';
import { of, throwError } from 'rxjs';
import { ProcoreComponent } from './procore.component';
import { ProcoreService } from 'src/app/core/services/procore.service';
import { LocationService } from 'src/app/core/services/location.service';
import { PeopleService } from 'src/app/core/services/people.service';
import { StatusLabelPipe } from 'src/app/shared/pipes/status-label.pipe';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';

describe('ProcoreComponent', () => {
  const toastr = jasmine.createSpyObj('ToastrService', ['success', 'error', 'warning']);

  let api: jasmine.SpyObj<any>;

  function open(connection: object, refusal = 'secrets_key_missing') {
    api = jasmine.createSpyObj('ProcoreService', ['getConnection', 'saveConnection', 'testConnection']);
    api.getConnection.and.returnValue(of(connection));
    api.saveConnection.and.returnValue(throwError(() => ({ error: { code: refusal } })));
    TestBed.configureTestingModule({
      declarations: [ProcoreComponent],
      imports: [FormsModule, ReactiveFormsModule, StatusLabelPipe],
      providers: [
        provideMockStore({ selectors: [{ selector: selectActiveCompany, value: { companyId: 'c1' } }] }),
        { provide: ProcoreService, useValue: api },
        { provide: LocationService, useValue: { getLocations: () => of([]) } },
        { provide: PeopleService, useValue: { getPeople: () => of([]) } },
        { provide: ToastrService, useValue: toastr },
      ],
      schemas: [NO_ERRORS_SCHEMA],
    });
    const fixture = TestBed.createComponent(ProcoreComponent);
    fixture.detectChanges();
    return fixture;
  }

  const connection = { companyId: 'c1', hasClientSecret: true, baseUrl: 'https://p', tokenUrl: 'https://t', enabled: true };

  it('says that Procore has to be connected again', () => {
    const fixture = open({ ...connection, needsReconnect: true });
    expect(fixture.nativeElement.querySelector('#procoreReconnect')).not.toBeNull();
  });

  it('says nothing of it when the connection works', () => {
    const fixture = open(connection);
    expect(fixture.nativeElement.querySelector('#procoreReconnect')).toBeNull();
  });

  it('says that the server is not ready to keep the secret', () => {
    open(connection).componentInstance.saveConnection();
    expect(toastr.error.calls.mostRecent().args[0]).toContain('SECRETS_KEY');
  });

  it('asks the administrator, not the office, when the server has no key', () => {
    const page = open({ ...connection, serverKeyMissing: true }).nativeElement;
    expect(page.querySelector('#procoreServerKey').textContent).toContain('SECRETS_KEY');
    expect(page.querySelector('#procoreReconnect')).toBeNull();
  });

  for (const [code, words] of [['address_refused', 'Procore address'], ['secret_needed', 'client secret again']]) {
    it(`says why it was not saved: ${code}`, () => {
      open(connection, code).componentInstance.saveConnection();
      expect(toastr.error.calls.mostRecent().args[0]).toContain(words);
    });
  }

  it('says why the test failed in its own words, not in the ones of the server', () => {
    const component = open(connection).componentInstance;
    api.testConnection.and.returnValue(of({ success: false, status: 'Failed', code: 'token_refused', message: 'Token endpoint returned 401.' }));

    component.testConnection();

    expect(toastr.warning.calls.mostRecent().args[0]).toContain('Procore did not accept');
  });
});
