import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed, discardPeriodicTasks, fakeAsync, tick } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { CheckEmailComponent } from './check-email.component';
import { RegistrationComponent } from './registration.component';

describe('Creating a company', () => {
  let http: HttpTestingController;
  let go: jasmine.Spy;

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [RegistrationComponent, CheckEmailComponent], providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    go = spyOn(TestBed.inject(Router), 'navigate').and.resolveTo(true);
  });

  afterEach(() => http.verify());

  function filled() {
    const c = TestBed.createComponent(RegistrationComponent).componentInstance;
    c.ngOnInit();
    c.userForm.setValue({ displayName: 'Luis', email: 'luis@x.com' });
    c.companyForm.setValue({ companyName: 'Techos Luis', companyEmail: 'info@luis.com', companyPhone: '', timeZone: 'America/New_York' });
    return c;
  }

  it('asks for no password, and shows the same page for any address', async () => {
    const c = filled();
    const done = c.onSubmit();
    const request = http.expectOne('/api/auth/sign-up');
    expect(request.request.body).toEqual({ email: 'luis@x.com', displayName: 'Luis', companyName: 'Techos Luis', companyEmail: 'info@luis.com', companyPhone: undefined, timeZone: 'America/New_York', language: 'en' });
    request.flush(null, { status: 202, statusText: 'x' });
    await done;
    expect(go).toHaveBeenCalledOnceWith(['/register/verify'], { state: { email: 'luis@x.com' } });
  });

  it('keeps what they typed when it fails', async () => {
    const c = filled();
    const done = c.onSubmit();
    http.expectOne('/api/auth/sign-up').error(new ProgressEvent('error'));
    await done;
    expect(c.errorMessage).toContain("couldn't reach Loqzen");
    expect(c.userForm.value.email).toBe('luis@x.com');
    expect(go).not.toHaveBeenCalled();
  });

  it('sends the email again only after a minute', fakeAsync(() => {
    history.replaceState({ email: 'luis@x.com' }, '');
    const fixture = TestBed.createComponent(CheckEmailComponent);
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('luis@x.com');
    void fixture.componentInstance.resend();
    http.expectNone('/api/auth/email/resend');
    tick(60_000);
    void fixture.componentInstance.resend();
    http.expectOne('/api/auth/email/resend').flush(null);
    expect(fixture.componentInstance.wait).toBe(60);
    discardPeriodicTasks();
    history.replaceState(null, '');
  }));

  it('without an address, it goes back to the form', () => {
    history.replaceState(null, '');
    TestBed.createComponent(CheckEmailComponent).detectChanges();
    expect(go).toHaveBeenCalledOnceWith(['/register']);
  });
});
