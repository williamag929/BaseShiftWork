import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AuthService } from 'src/app/core/services/auth.service';
import { SessionService } from 'src/app/core/services/session.service';
import { AccountComponent } from './account.component';

const device = (sessionId: string, current = false, name: string | null = 'Pixel') => ({ sessionId, client: 'phone', device: name, createdAt: '2026-12-01T00:00:00Z', lastUsedAt: '2026-12-20T00:00:00Z', current });

describe('AccountComponent', () => {
  let fixture: ComponentFixture<AccountComponent>;
  let http: HttpTestingController;
  const root = () => fixture.nativeElement as HTMLElement;
  const settle = async () => { for (let i = 0; i < 3; i++) { await new Promise((r) => setTimeout(r)); fixture.detectChanges(); } };
  const devices = async (...list: object[]) => { http.expectOne('/api/auth/sessions').flush(list); await settle(); };

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [AccountComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting(),
        { provide: AuthService, useValue: {} }, { provide: SessionService, useValue: { me$: of({ displayName: 'Ana', email: 'ana@x.com', emailVerified: true, secondStepOn: false }) } }],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(AccountComponent);
    fixture.detectChanges();
    await settle();
  });

  afterEach(() => http.verify());

  it('changes the password, and checks it before asking', async () => {
    await devices(device('1', true));
    const c = fixture.componentInstance;
    Object.assign(c, { current: 'old', password: 'short', repeated: 'short' });
    await c.changePassword();
    expect(c.problem).toContain('10 characters');
    Object.assign(c, { password: 'tejas rojas 2027', repeated: 'tejas rojas 2027' });
    let done = c.changePassword();
    http.expectOne('/api/auth/password/change').flush({ code: 'wrong_password' }, { status: 403, statusText: 'x' });
    await done;
    expect(c.problem).toContain("That isn't your Loqzen password.");
    done = c.changePassword();
    const request = http.expectOne('/api/auth/password/change');
    expect(request.request.body).toEqual({ current: 'old', password: 'tejas rojas 2027' });
    request.flush(null);
    await settle();
    await devices(device('1', true));
    await done;
    expect(root().textContent).toContain('Password changed.');
    expect(c.current + c.password + c.repeated).toBe('');
  });

  it('signs out of all the others, never of this one', async () => {
    await devices(device('1', true), device('2'), device('3', false, null));
    expect(root().querySelectorAll('li button').length).toBe(2);
    expect(root().querySelector('li button')!.getAttribute('aria-label')).toBe('Sign out of Pixel');
    Array.from(root().querySelectorAll('button')).find((b) => b.textContent!.includes('all the others'))!.click();
    for (const id of ['2', '3']) {
      http.expectOne({ method: 'DELETE', url: `/api/auth/sessions/${id}` }).flush(null);
      await settle();
    }
    await devices(device('1', true));
    expect(root().querySelectorAll('li button').length).toBe(0);
  });
});
