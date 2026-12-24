import { Observable } from 'rxjs';
import { of } from 'rxjs';
import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { AuthService } from 'src/app/core/services/auth.service';
import { SessionService } from 'src/app/core/services/session.service';
import { SecondStepComponent } from './second-step.component';

describe('SecondStepComponent', () => {
  let fixture: ComponentFixture<SecondStepComponent>;
  let http: HttpTestingController;
  let go: jasmine.Spy;
  let me: any;
  const signOut = jasmine.createSpy('signOut');
  const root = () => fixture.nativeElement as HTMLElement;
  const settle = async () => { for (let i = 0; i < 3; i++) { await new Promise((r) => setTimeout(r)); fixture.detectChanges(); } };
  const url = (path: string) => `/api/auth/second-step/${path}`;
  const press = async (text: string) => { Array.from(root().querySelectorAll('button')).find((b) => b.textContent!.includes(text))!.click(); await settle(); };

  async function open(person: object, next?: string) {
    me = { email: 'ana@x.com', emailVerified: true, secondStepOn: false, secondStepRequired: true, ...person };
    const session = { get me() { return me; }, reload: async () => me };
    TestBed.configureTestingModule({
      imports: [SecondStepComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting(), { provide: SessionService, useValue: session }, { provide: AuthService, useValue: { signOut } },
        { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: convertToParamMap(next ? { next } : {}) } } }],
    });
    http = TestBed.inject(HttpTestingController);
    go = spyOn(TestBed.inject(Router), 'navigateByUrl').and.resolveTo(true);
    fixture = TestBed.createComponent(SecondStepComponent);
    fixture.detectChanges();
    await settle();
  }

  async function type(values: Record<string, string>) {
    for (const [id, value] of Object.entries(values)) {
      const input = root().querySelector<HTMLInputElement>(`#${id}`)!;
      input.value = value;
      input.dispatchEvent(new Event('input'));
    }
    await settle();
  }

  async function reachCodes(next?: string) {
    await open({}, next);
    await type({ password: 'secret' });
    await press('Continue');
    const start = http.expectOne(url('start'));
    expect(start.request.body).toEqual({ password: 'secret' });
    start.flush({ secret: 'ABCDEFGH', uri: 'otpauth://totp/Loqzen:ana%40x.com?secret=ABCDEFGH&issuer=Loqzen' });
    await settle();
    expect(root().querySelector('img')!.src).toMatch(/^data:image\//);
    expect(root().textContent).toContain('ABCD EFGH');
    await type({ code: '123456' });
    await press('Turn on');
    http.expectOne(url('confirm')).flush({ codes: ['one-1', 'two-2'] });
    await settle();
  }

  afterEach(() => http.verify());

  it('password, app, code and recovery codes, and back to where they were', async () => {
    await reachCodes('/dashboard/people');
    expect(root().textContent).toContain('one-1');
    expect(go).not.toHaveBeenCalled();
    await press('I saved my codes');
    expect(go).toHaveBeenCalledOnceWith('/dashboard/people');
  });

  it('asks before leaving without saving the codes', async () => {
    await reachCodes();
    const ask = spyOn(TestBed.inject(ConfirmService), 'ask').and.returnValue(of(false));
    let left: boolean | undefined;
    (fixture.componentInstance.canLeave() as Observable<boolean>).subscribe((answer) => (left = answer));
    expect(left).toBeFalse();
    const closing = new Event('beforeunload', { cancelable: true });
    fixture.componentInstance.beforeUnload(closing);
    expect(closing.defaultPrevented).toBeTrue();
    await press('I saved my codes');
    ask.calls.reset();
    expect(fixture.componentInstance.canLeave()).toBeTrue();
    expect(ask).not.toHaveBeenCalled();
  });

  it('tells an Admin why', async () => {
    await open({}, '/dashboard');
    expect(root().textContent).toContain('Admins need a second step.');
    expect(root().textContent).not.toContain('Choose another company'); // there is only one
    await press('Log out');
    expect(signOut).toHaveBeenCalled();
  });

  it('goes on when it was already turned on in another page', async () => {
    await open({ secondStepOn: true }, '/dashboard');
    expect(go).toHaveBeenCalledOnceWith('/dashboard');
  });

  it('first confirms the email', async () => {
    await open({ emailVerified: false }, '/dashboard');
    expect(root().querySelector('#password')).toBeNull();
    await press('Send the link again');
    http.expectOne('/api/auth/email/resend').flush(null);
    await settle();
    expect(root().textContent).toContain('Link sent to ana@x.com');
    me = { ...me, emailVerified: true };
    await press('I confirmed it');
    expect(root().querySelector('#password')).not.toBeNull();
  });

  it('moves to another phone with a recovery code', async () => {
    await open({ secondStepOn: true });
    await type({ password: 'secret', code: 'one-1' });
    await press('Move to another phone');
    const off = http.expectOne(url('disable'));
    expect(off.request.body).toEqual({ password: 'secret', code: 'one-1' });
    me = { ...me, secondStepOn: false };
    off.flush(null);
    await settle();
    http.expectOne(url('start')).flush({ secret: 'NEWNEWNE', uri: 'otpauth://x' });
    await settle();
    expect(root().textContent).toContain('NEWN EWNE');
  });

  it('only somebody who may live without it can turn it off', async () => {
    await open({ secondStepOn: true });
    expect(root().textContent).not.toContain('Turn off');
    TestBed.resetTestingModule();
    await open({ secondStepOn: true, secondStepRequired: false });
    await type({ password: 'secret', code: '123456' });
    await press('Turn off');
    http.expectOne(url('disable')).flush({ code: 'wrong_code' }, { status: 400, statusText: 'x' });
    await settle();
    expect(root().querySelector('[role=alert]')!.textContent).toContain("That code isn't right.");
  });
});
