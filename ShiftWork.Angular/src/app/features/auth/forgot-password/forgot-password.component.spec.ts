import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ForgotPasswordComponent } from './forgot-password.component';

describe('ForgotPasswordComponent', () => {
  it('sends the link, and never says whether the address has an account', async () => {
    TestBed.configureTestingModule({ imports: [ForgotPasswordComponent], providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const fixture = TestBed.createComponent(ForgotPasswordComponent);
    const http = TestBed.inject(HttpTestingController);
    const c = fixture.componentInstance;
    c.email = ' ana@x.com ';
    let done = c.submit();
    http.expectOne('/api/auth/password/forgot').error(new ProgressEvent('error'));
    await done;
    expect(c.problem).toContain("couldn't reach Loqzen");
    done = c.submit();
    const request = http.expectOne('/api/auth/password/forgot');
    expect(request.request.body).toEqual({ email: 'ana@x.com' });
    request.flush(null);
    await done;
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('If ana@x.com has an account');
  });
});
