import { HTTP_INTERCEPTORS, HttpClient, provideHttpClient, withInterceptorsFromDi } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed, fakeAsync, tick } from '@angular/core/testing';
import { ToastrService } from 'ngx-toastr';
import { environment } from 'src/environments/environment';
import { SessionService } from '../services/session.service';
import { AuthInterceptor } from './auth.interceptor';

describe('AuthInterceptor and an answer for a limited member', () => {
  it('says it in one sentence, to the screen and to whoever asked', fakeAsync(() => {
    const toastr = jasmine.createSpyObj('ToastrService', ['warning']);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptorsFromDi()), provideHttpClientTesting(),
        { provide: HTTP_INTERCEPTORS, useClass: AuthInterceptor, multi: true },
        { provide: SessionService, useValue: { token: () => Promise.resolve('t') } },
        { provide: ToastrService, useValue: toastr },
      ],
    });
    let message = '';
    TestBed.inject(HttpClient).get(`${environment.apiUrl}/companies/co/roles`).subscribe({ error: e => (message = e.error.message) });
    tick();
    TestBed.inject(HttpTestingController).expectOne(() => true).flush({ code: 'site_limited' }, { status: 403, statusText: 'Forbidden' });
    tick();

    expect(toastr.warning).toHaveBeenCalledTimes(1);
    const said = toastr.warning.calls.mostRecent().args[0];
    expect(said).toContain('access to every site');
    expect(message).toBe(said);
  }));
});
