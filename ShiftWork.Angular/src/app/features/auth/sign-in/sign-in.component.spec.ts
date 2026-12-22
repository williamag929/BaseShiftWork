import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { SessionService } from 'src/app/core/services/session.service';
import { SignInComponent } from './sign-in.component';

describe('SignInComponent', () => {
  let fixture: ComponentFixture<SignInComponent>;
  let session: jasmine.SpyObj<SessionService>;
  let go: jasmine.Spy;
  const root = () => fixture.nativeElement as HTMLElement;
  const settle = async () => { for (let i = 0; i < 3; i++) { await new Promise((r) => setTimeout(r)); fixture.detectChanges(); } };
  const fails = (status: number, code?: string) => new HttpErrorResponse({ status, error: code ? { code } : null });
  const went = () => String(go.calls.mostRecent()?.args[0] ?? '');

  async function open(next?: string, found: 'in' | 'out' | 'offline' = 'out') {
    session = jasmine.createSpyObj('SessionService', ['restore', 'signIn', 'signInCode']);
    session.restore.and.resolveTo(found);
    TestBed.configureTestingModule({
      imports: [SignInComponent],
      providers: [provideRouter([]), { provide: SessionService, useValue: session },
        { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: convertToParamMap(next ? { next } : {}) } } }],
    });
    go = spyOn(TestBed.inject(Router), 'navigateByUrl').and.resolveTo(true);
    fixture = TestBed.createComponent(SignInComponent);
    fixture.detectChanges();
    await settle();
  }

  async function fill(values: Record<string, string>) {
    for (const [id, value] of Object.entries(values)) {
      const input = root().querySelector<HTMLInputElement>(`#${id}`)!;
      input.value = value;
      input.dispatchEvent(new Event('input'));
    }
    await settle();
    root().querySelector('form')!.dispatchEvent(new Event('submit'));
    await settle();
  }

  it('signs in and goes to choose the company, which chooses by itself when there is only one', async () => {
    await open();
    session.signIn.and.resolveTo({ companies: [] } as any);
    root().querySelector<HTMLInputElement>('input[name=remember]')!.click();
    await fill({ email: ' ana@x.com ', password: 'secret' });
    expect(session.signIn).toHaveBeenCalledOnceWith('ana@x.com', 'secret', true);
    expect(went()).toBe('/company-switch');
  });

  const answers: [number, string | undefined, string][] = [
    [401, 'wrong_sign_in', "That email or password isn't right."], [429, undefined, 'Too many tries'], [0, undefined, "couldn't reach Loqzen"], [500, undefined, "couldn't reach Loqzen"],
  ];
  for (const [status, code, sentence] of answers) {
    it(`says what happened: ${status}`, async () => {
      await open();
      session.signIn.and.rejectWith(fails(status, code));
      await fill({ email: 'ana@x.com', password: 'secret' });
      expect(root().querySelector('[role=alert]')!.textContent).toContain(sentence);
      expect(root().querySelector<HTMLInputElement>('#password')!.value).toBe('secret');
      expect(go).not.toHaveBeenCalled();
    });
  }

  it('asks for the code and keeps the page they wanted', async () => {
    await open('/dashboard/people');
    session.signIn.and.resolveTo({ ticket: 'T' });
    await fill({ email: 'ana@x.com', password: 'secret' });
    session.signInCode.and.rejectWith(fails(400, 'wrong_code'));
    await fill({ code: '111111' });
    expect(root().textContent).toContain("That code isn't right.");
    session.signInCode.and.resolveTo({} as any);
    await fill({ code: '222222' });
    expect(session.signInCode).toHaveBeenCalledWith('T', '222222');
    expect(went()).toBe('/company-switch?next=%2Fdashboard%2Fpeople');
  });

  it('an old ticket goes back to the password and says why', async () => {
    await open();
    session.signIn.and.resolveTo({ ticket: 'T' });
    await fill({ email: 'ana@x.com', password: 'secret' });
    session.signInCode.and.rejectWith(fails(401, 'ticket_expired'));
    await fill({ code: '111111' });
    expect(root().querySelector('#password')).not.toBeNull();
    expect(root().textContent).toContain('That took too long.');
  });

  it('someone already signed in goes on, and pages about the person need no company', async () => {
    await open('/account', 'in');
    expect(went()).toBe('/account');
  });

  it('ignores an address of another site', async () => {
    await open('https://evil.com', 'in');
    expect(went()).toBe('/company-switch');
  });

  it('without connection it says they are still signed in, and tries again', async () => {
    await open(undefined, 'offline');
    expect(root().textContent).toContain('You are not signed out.');
    session.restore.and.resolveTo('in');
    root().querySelector('button')!.click();
    await settle();
    expect(went()).toBe('/company-switch');
  });
});
