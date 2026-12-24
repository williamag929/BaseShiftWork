import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import { HTTP_INTERCEPTORS, HttpClient, provideHttpClient, withInterceptorsFromDi } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { MockStore, provideMockStore } from '@ngrx/store/testing';
import { forgetCompanies } from 'src/app/store/company/company.actions';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';
import { AuthInterceptor } from '../interceptors/auth.interceptor';
import { PageService } from './page.service';
import { Me, SessionService, WebSession, browserName } from './session.service';

const ME: Me = {
  accountId: 'ana', email: 'ana@x.com', emailVerified: true, displayName: 'Ana', secondStepOn: false, secondStepRequired: true,
  companies: [{ companyId: 'A', name: 'Techos A', roles: ['Admin'], personId: 7 }, { companyId: 'B', name: 'Techos B', roles: ['Empleado'], personId: 9 }],
};
let made = 0;
const token = (account: string) => `x.${btoa(JSON.stringify({ sub: account, n: ++made }))}.y`;
const web = (minutes = 15, account = 'ana'): WebSession => ({ accessToken: token(account), accessExpiresAt: new Date(Date.now() + minutes * 60_000).toISOString(), sessionExpiresAt: '' });
const settle = () => new Promise((r) => setTimeout(r));

describe('SessionService', () => {
  let session: SessionService;
  let http: HttpTestingController;
  let client: HttpClient;
  let store: MockStore;
  let page: jasmine.SpyObj<PageService>;
  let router: { url: string; navigate: jasmine.Spy };
  let other: BroadcastChannel;

  beforeEach(() => {
    page = jasmine.createSpyObj('PageService', ['open']);
    router = { url: '/dashboard/people', navigate: jasmine.createSpy('navigate') };
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptorsFromDi()), provideHttpClientTesting(), provideMockStore({ selectors: [{ selector: selectActiveCompany, value: null }] }),
        { provide: HTTP_INTERCEPTORS, useClass: AuthInterceptor, multi: true }, { provide: PageService, useValue: page }, { provide: Router, useValue: router },
      ],
    });
    session = TestBed.inject(SessionService);
    http = TestBed.inject(HttpTestingController);
    client = TestBed.inject(HttpClient);
    store = TestBed.inject(MockStore);
    spyOn(store, 'dispatch');
    other = new BroadcastChannel('loqzen-session');
  });

  afterEach(() => { other.close(); http.verify(); });

  const auth = (r: TestRequest) => r.request.headers.get('Authorization');
  async function signedIn(answer = web()): Promise<string> {
    const done = session.start(answer);
    await settle();
    http.expectOne('/api/auth/me').flush(ME);
    await done;
    return `Bearer ${answer.accessToken}`;
  }
  /** The lock among pages takes a moment. */
  async function renewal(): Promise<TestRequest> {
    for (let i = 0; i < 100; i++) {
      const [request] = http.match('/api/auth/renew');
      if (request) return request;
      await new Promise((r) => setTimeout(r, 5));
    }
    return http.expectOne('/api/auth/renew');
  }

  it('signs in and reads the account', async () => {
    const answer = session.signIn('ana@x.com', 'secret', true);
    const request = http.expectOne('/api/auth/sign-in');
    expect(request.request.body).toEqual({ email: 'ana@x.com', password: 'secret', client: 'web', device: browserName(), remember: true });
    request.flush(web());
    await settle();
    http.expectOne('/api/auth/me').flush(ME);
    expect(await answer).toEqual(ME);
    expect(session.me).toEqual(ME);
  });

  it('answers with the ticket when a code is needed', async () => {
    const answer = session.signIn('ana@x.com', 'secret', false);
    http.expectOne('/api/auth/sign-in').flush({ secondStep: true, ticket: 'T' });
    expect(await answer).toEqual({ ticket: 'T' });
    expect(session.me).toBeNull();
  });

  it('restores once per page load, for every caller', async () => {
    const all = Promise.all([session.restore(), session.restore(), session.token()]);
    (await renewal()).flush(web());
    await settle();
    http.expectOne('/api/auth/me').flush(ME);
    const [first, second] = await all;
    expect([first, second, await session.restore()]).toEqual(['in', 'in', 'in']);
  });

  it('restore: 401 is out, no network is offline, and offline may be asked again', async () => {
    let result = session.restore();
    (await renewal()).error(new ProgressEvent('error'));
    expect(await result).toBe('offline');
    result = session.restore();
    (await renewal()).flush(null, { status: 401, statusText: 'x' });
    expect(await result).toBe('out');
    expect(page.open).not.toHaveBeenCalled();
  });

  it('ten requests with an old token share one renewal', async () => {
    await signedIn(web(0.5));
    for (let i = 0; i < 10; i++) client.get(`/api/things/${i}`).subscribe();
    const fresh = web();
    (await renewal()).flush(fresh);
    await settle();
    for (let i = 0; i < 10; i++) expect(auth(http.expectOne(`/api/things/${i}`))).toBe(`Bearer ${fresh.accessToken}`);
  });

  it('two pages renew one after the other', async () => {
    let release!: () => void;
    const otherPage = navigator.locks.request('loqzen-renew', () => new Promise<void>((r) => (release = r)));
    const wait = () => new Promise((r) => setTimeout(r, 30));
    await wait();
    const result = session.renew();
    await wait();
    http.expectNone('/api/auth/renew');
    release();
    await otherPage;
    (await renewal()).flush(web());
    expect(await result).toBe('renewed');
  });

  it('a 401 renews and repeats once, and a second 401 signs nobody out', async () => {
    const old = await signedIn();
    let status = 0;
    client.get('/api/x').subscribe({ error: (e) => (status = e.status) });
    await settle();
    const first = http.expectOne('/api/x');
    expect(auth(first)).toBe(old);
    first.flush(null, { status: 401, statusText: 'x' });
    const fresh = web();
    (await renewal()).flush(fresh);
    await settle();
    const second = http.expectOne('/api/x');
    expect(auth(second)).toBe(`Bearer ${fresh.accessToken}`);
    second.flush(null, { status: 401, statusText: 'x' });
    expect(status).toBe(401);
    expect(session.me).not.toBeNull();
    expect(page.open).not.toHaveBeenCalled();
  });

  for (const status of [0, 500, 503]) {
    it(`a renewal that fails with ${status} keeps the person signed in`, async () => {
      await signedIn();
      const result = session.renew();
      const request = await renewal();
      if (status) request.flush(null, { status, statusText: 'x' }); else request.error(new ProgressEvent('error'));
      expect(await result).toBe('offline');
      expect(session.me).not.toBeNull();
      expect(page.open).not.toHaveBeenCalled();
    });
  }

  it('when the session ended it forgets everything and asks to sign in, to come back to the same page', async () => {
    await signedIn();
    const result = session.renew();
    (await renewal()).flush(null, { status: 401, statusText: 'x' });
    expect(await result).toBe('ended');
    expect(session.me).toBeNull();
    expect(store.dispatch).toHaveBeenCalledWith(forgetCompanies());
    expect(page.open).toHaveBeenCalledOnceWith('/auth/sign-in?next=%2Fdashboard%2Fpeople');
  });

  it('answers no to a question left open when the session ends', async () => {
    const dismiss = spyOn(TestBed.inject(ConfirmService), 'dismiss');
    await signedIn();
    const result = session.renew();
    (await renewal()).flush(null, { status: 401, statusText: 'x' });
    await result;
    expect(dismiss).toHaveBeenCalled();
  });

  it('at an address that can not renew it asks to sign in, which says what to do', async () => {
    const result = session.restore();
    (await renewal()).flush(null, { status: 403, statusText: 'x' });
    expect(await result).toBe('out');
  });

  it('a renewal that belongs to somebody else ends this page', async () => {
    await signedIn();
    const result = session.renew();
    (await renewal()).flush(web(15, 'bea'));
    expect(await result).toBe('ended');
    expect(session.me).toBeNull();
  });

  it('signs out here and in the other pages', async () => {
    const old = await signedIn();
    const heard = new Promise((r) => (other.onmessage = (e) => e.data.type === 'out' && r(e.data)));
    const done = session.signOut();
    await settle();
    const request = http.expectOne('/api/auth/sign-out');
    expect(auth(request)).toBe(old);
    request.flush(null, { status: 204, statusText: 'x' });
    await done;
    expect(await heard).toEqual({ type: 'out' });
    expect(session.me).toBeNull();
    expect(store.dispatch).toHaveBeenCalledWith(forgetCompanies());
    expect(page.open).toHaveBeenCalledOnceWith('/auth/sign-in');
  });

  it('after the account is deleted it forgets everything, tells the other pages and says so', async () => {
    await signedIn();
    // The message of signing in may still be on its way.
    const heard = new Promise((r) => (other.onmessage = ({ data }) => data.type === 'out' && r(data)));
    session.deleted();
    expect(await heard).toEqual({ type: 'out' });
    expect(session.me).toBeNull();
    expect(store.dispatch).toHaveBeenCalledWith(forgetCompanies());
    expect(page.open).toHaveBeenCalledOnceWith('/delete-account?done=1');
  });

  it('without connection it does not pretend to have signed out', async () => {
    await signedIn();
    const done = session.signOut();
    await settle();
    http.expectOne('/api/auth/sign-out').error(new ProgressEvent('error'));
    await expectAsync(done).toBeRejected();
    expect(session.me).not.toBeNull();
    expect(page.open).not.toHaveBeenCalled();
  });

  for (const [message, leaves] of [[{ type: 'out' }, true], [{ type: 'in', accountId: 'bea' }, true], [{ type: 'in', accountId: 'ana' }, false]] as const) {
    it(`another page says ${JSON.stringify(message)}`, async () => {
      await signedIn();
      other.postMessage(message);
      await new Promise((r) => setTimeout(r, 50));
      expect(session.me === null).toBe(leaves);
    });
  }

  it('forgets a stored company that is not theirs', async () => {
    store.overrideSelector(selectActiveCompany, { companyId: 'Z' } as any);
    store.refreshState();
    await signedIn();
    expect(store.dispatch).toHaveBeenCalledWith(forgetCompanies());
  });

  it('keeps a stored company that is theirs', async () => {
    store.overrideSelector(selectActiveCompany, { companyId: 'B' } as any);
    store.refreshState();
    await signedIn();
    expect(store.dispatch).not.toHaveBeenCalled();
  });

  it('writes no token to the storage of the browser', async () => {
    const written = spyOn(Storage.prototype, 'setItem');
    await signedIn();
    const result = session.renew();
    (await renewal()).flush(web());
    await result;
    expect(written).not.toHaveBeenCalled();
  });

  it('sends the token only to our API', async () => {
    await signedIn();
    for (const url of ['https://bucket.s3.amazonaws.com/x', 'https://evil.com/api/x', '/apis/x', '/api/auth/password/forgot']) {
      client.get(url).subscribe();
      await settle();
      expect(auth(http.expectOne(url))).withContext(url).toBeNull();
    }
  });

  it('measures with the clock of the server', async () => {
    const done = session.signIn('a', 'b', false);
    const hour = 3_600_000; // This computer is an hour ahead: by its clock the token is already old.
    http.expectOne('/api/auth/sign-in').flush({ ...web(), accessExpiresAt: new Date(Date.now() - hour + 900_000).toISOString() }, { headers: { Date: new Date(Date.now() - hour).toUTCString() } });
    await settle();
    http.expectOne('/api/auth/me').flush(ME);
    await done;
    expect(await session.token()).not.toBeNull(); // http.verify() fails if it asked for a renewal
  });

  it('asks for the second step where the person is Admin, and only there', async () => {
    await signedIn();
    expect([session.needsSecondStep('A'), session.needsSecondStep('B'), session.needsSecondStep(undefined)]).toEqual([true, false, false]);
    client.get('/api/companies/A/people').subscribe({ error: () => {} });
    await settle();
    http.expectOne('/api/companies/A/people').flush({ code: 'second_step_required' }, { status: 403, statusText: 'x' });
    expect(router.navigate).toHaveBeenCalledOnceWith(['/account/second-step'], { queryParams: { next: '/dashboard/people' } });
  });

  it('names the browser', () => {
    expect(browserName('Mozilla/5.0 (Windows NT 10.0) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0 Safari/537.36 Edg/140.0')).toBe('Edge · Windows');
    expect(browserName('Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605 Version/18.0 Mobile Safari/604')).toBe('Safari · iOS');
  });
});
