import { Location } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { SessionService, browserName } from 'src/app/core/services/session.service';
import { environment } from 'src/environments/environment';
import { AccountLinkComponent, AccountLinkKind } from './account-link.component';

describe('AccountLinkComponent', () => {
  let fixture: ComponentFixture<AccountLinkComponent>;
  let http: HttpTestingController;
  let location: jasmine.SpyObj<Location>;
  let session: jasmine.SpyObj<SessionService>;
  const WEB = { accessToken: 'A', accessExpiresAt: '', sessionExpiresAt: '' };
  const url = (path: string) => `${environment.apiUrl}/auth/${path}`;
  const text = () => (fixture.nativeElement as HTMLElement).textContent!;
  const settle = async () => { await new Promise(r => setTimeout(r)); fixture.detectChanges(); await fixture.whenStable(); fixture.detectChanges(); };

  async function open(kind: AccountLinkKind, token: string | null = 'TOKEN') {
    location = jasmine.createSpyObj('Location', ['replaceState', 'path']);
    location.path.and.returnValue(`/auth/x?token=${token}`);
    session = jasmine.createSpyObj('SessionService', ['start', 'signInCode']);
    session.start.and.resolveTo({} as any);
    TestBed.configureTestingModule({
      imports: [AccountLinkComponent],
      providers: [provideRouter([]), { provide: SessionService, useValue: session },
        provideHttpClient(), provideHttpClientTesting(), { provide: Location, useValue: location },
        { provide: ActivatedRoute, useValue: { snapshot: { data: { kind }, queryParamMap: convertToParamMap(token ? { token } : {}) } } }],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(AccountLinkComponent);
    await settle();
  }

  async function type(password: string, confirmation?: string) {
    const c = fixture.componentInstance;
    c.password = password;
    c.confirmation = confirmation ?? password;
    (fixture.nativeElement as HTMLElement).querySelector('form')!.dispatchEvent(new Event('submit'));
    await settle();
  }

  /** Presses the button that goes on, and says where it goes. */
  async function continues(): Promise<string> {
    const go = spyOn(TestBed.inject(Router), 'navigateByUrl').and.resolveTo(true);
    const buttons = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('button'));
    buttons.find((b) => b.textContent!.includes('Continue'))!.click();
    await settle();
    return String(go.calls.mostRecent().args[0]);
  }

  afterEach(() => http.verify());

  for (const kind of ['reset', 'create'] as const) {
    it(`${kind}: sends the password only when it is long enough and both match`, async () => {
      await open(kind);
      await type('short');
      expect(text()).toContain('10 characters or more.');
      await type('tejas rojas 2027', 'tejas rojas 2028');
      expect(text()).toContain('The two passwords are different.');
      await type('tejas rojas 2027');
      const request = http.expectOne(url('password/reset'));
      expect(request.request.body).toEqual({ token: 'TOKEN', password: 'tejas rojas 2027' });
      request.flush(null, { status: 204, statusText: 'No Content' });
      await settle();
      expect(text()).toContain('All set');
    });
  }

  it('invitation: a new person chooses a password twice', async () => {
    await open('invitation');
    http.expectOne(url('invitations/TOKEN')).flush({ companyName: 'Techos Peña', personName: 'Ana', email: 'ana@x.com', hasAccount: false });
    await settle();
    expect(text()).toContain('Join Techos Peña');
    expect(fixture.nativeElement.querySelector('#confirmation')).not.toBeNull();
    await type('tejas rojas 2027');
    http.expectOne(url('invitations/accept')).flush(WEB);
    await settle();
    expect(text()).toContain('You now belong to Techos Peña');
    expect(session.start).toHaveBeenCalledOnceWith(WEB);
    expect(await continues()).toBe('/company-switch');
  });

  it('invitation: someone with an account enters their password once', async () => {
    await open('invitation');
    http.expectOne(url('invitations/TOKEN')).flush({ companyName: 'Techos Peña', personName: 'Ana', email: 'ana@x.com', hasAccount: true });
    await settle();
    expect(fixture.nativeElement.querySelector('#confirmation')).toBeNull();
    await type('old', '');
    http.expectOne(url('invitations/accept')).flush({ code: 'wrong_sign_in' }, { status: 401, statusText: 'Unauthorized' });
    await settle();
    expect(text()).toContain("That isn't your Loqzen password.");
  });

  it('invitation: someone with a second step types the code here', async () => {
    await open('invitation');
    http.expectOne(url('invitations/TOKEN')).flush({ companyName: 'Techos Peña', personName: 'Ana', email: 'ana@x.com', hasAccount: true });
    await settle();
    await type('old', '');
    http.expectOne(url('invitations/accept')).flush({ secondStep: true, ticket: 'T' });
    await settle();
    expect(text()).toContain('Enter your code');
    session.signInCode.and.resolveTo({} as any);
    const input = fixture.nativeElement.querySelector('#code') as HTMLInputElement;
    input.value = '123456';
    input.dispatchEvent(new Event('input'));
    (fixture.nativeElement as HTMLElement).querySelector('form')!.dispatchEvent(new Event('submit'));
    await settle();
    expect(session.signInCode).toHaveBeenCalledOnceWith('T', '123456');
    expect(await continues()).toBe('/company-switch');
  });

  it('verify: a new company goes on to its first steps, without typing the password again', async () => {
    await open('verify');
    http.expectOne(url('email/verify')).flush({ code: 'password_required' }, { status: 400, statusText: 'Bad Request' });
    await settle();
    await type('tejas rojas 2027');
    const request = http.expectOne(url('email/verify'));
    expect(request.request.body).toEqual({ token: 'TOKEN', password: 'tejas rojas 2027', client: 'web', device: browserName() });
    request.flush(WEB);
    await settle();
    expect(session.start).toHaveBeenCalledOnceWith(WEB);
    expect(await continues()).toBe('/company-switch?next=%2Fonboarding');
  });

  it('verify: a link opened again after the reply was lost leads to sign in', async () => {
    await open('verify');
    http.expectOne(url('email/verify')).flush({ code: 'already_confirmed' }, { status: 409, statusText: 'Conflict' });
    await settle();
    expect(text()).toContain('Your email is confirmed.');
    expect(fixture.nativeElement.querySelector('a[href="/auth/sign-in"]')).not.toBeNull();
    expect(session.start).not.toHaveBeenCalled();
  });

  it('when the account can not be read after the link worked, it asks to sign in', async () => {
    await open('verify');
    session.start.and.rejectWith(new Error('offline'));
    http.expectOne(url('email/verify')).flush(WEB);
    await settle();
    expect(text()).toContain('Your email is confirmed.');
    expect(fixture.nativeElement.querySelector('a[href="/auth/sign-in"]')).not.toBeNull();
  });

  it('verify: confirms by itself, and asks for a password only when there is none', async () => {
    await open('verify');
    http.expectOne(url('email/verify')).flush({ code: 'password_required' }, { status: 400, statusText: 'Bad Request' });
    await settle();
    await type('tejas rojas 2027');
    http.expectOne(url('email/verify')).flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    expect(text()).toContain('Your email is confirmed.');
  });

  for (const [kind, path] of [['verify', 'email/verify'], ['invitation', 'invitations/TOKEN']] as [AccountLinkKind, string][]) {
    it(`${kind}: without connection it offers to try again, not a password`, async () => {
      await open(kind);
      http.expectOne(url(path)).error(new ProgressEvent('error'));
      await settle();
      expect(text()).toContain("couldn't reach Loqzen");
      expect(fixture.nativeElement.querySelector('#password')).toBeNull();
      (fixture.nativeElement as HTMLElement).querySelector('button')!.click();
      http.expectOne(url(path)).flush({ code: 'link_expired' }, { status: 404, statusText: 'Not Found' });
      await settle();
      expect(text()).toContain('This link no longer works');
    });
  }

  const answers: [number, string, string][] = [
    [400, 'too_common', 'Many people use that password'], [400, 'same_as_email', "can't be your email"],
    [409, 'company_email_taken', 'Another company already uses'], [429, '', 'Too many tries'], [0, '', "couldn't reach Loqzen"],
  ];
  for (const [status, code, sentence] of answers) {
    it(`says what happened: ${status} ${code}`, async () => {
      await open('reset');
      await type('tejas rojas 2027');
      const request = http.expectOne(url('password/reset'));
      if (status === 0) request.error(new ProgressEvent('error')); else request.flush(code ? { code } : null, { status, statusText: 'x' });
      await settle();
      expect(text()).toContain(sentence);
    });
  }

  it('a spent link says so, and a missing token never calls the server', async () => {
    await open('reset');
    await type('tejas rojas 2027');
    http.expectOne(url('password/reset')).flush({ code: 'link_expired' }, { status: 404, statusText: 'Not Found' });
    await settle();
    expect(text()).toContain('This link no longer works');
    TestBed.resetTestingModule();
    await open('invitation', null);
    expect(text()).toContain('This link no longer works');
  });

  it('takes the token out of the address bar', async () => {
    await open('reset');
    expect(location.replaceState).toHaveBeenCalledOnceWith('/auth/x');
  });
});
