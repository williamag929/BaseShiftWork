import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { SessionService } from 'src/app/core/services/session.service';
import { DeleteAccountComponent } from './delete-account.component';

const preview = (more: object = {}) => ({ secondStepOn: false, companies: ['Techos'], closingCompanies: [], blockers: [], ...more });

describe('DeleteAccountComponent', () => {
  let fixture: ComponentFixture<DeleteAccountComponent>;
  let http: HttpTestingController;
  let session: jasmine.SpyObj<SessionService>;
  const root = () => fixture.nativeElement as HTMLElement;
  const settle = async () => { for (let i = 0; i < 3; i++) { await new Promise((r) => setTimeout(r)); fixture.detectChanges(); } };
  const button = (text: string) => Array.from(root().querySelectorAll('button')).find((b) => b.textContent!.includes(text));
  const open = async (more: object = {}) => {
    http.expectOne('/api/auth/account/deletion').flush(preview(more));
    await settle();
  };

  beforeEach(async () => {
    session = jasmine.createSpyObj('SessionService', ['deleted']);
    TestBed.configureTestingModule({
      imports: [DeleteAccountComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting(), { provide: SessionService, useValue: session }],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(DeleteAccountComponent);
    fixture.detectChanges();
    await settle();
  });

  afterEach(() => http.verify());

  it('says what is erased and what stays, and asks twice before deleting', async () => {
    await open({ secondStepOn: true });
    expect(root().textContent).toContain('What is erased');
    expect(root().textContent).toContain('What stays with your company');
    Object.assign(fixture.componentInstance, { password: 'tejas rojas 2027', code: ' 123456 ' });
    fixture.detectChanges();
    button('Delete my account')!.click();
    fixture.detectChanges();
    http.expectNone('/api/auth/account/delete');
    button('Yes, delete it')!.click();
    const request = http.expectOne('/api/auth/account/delete');
    expect(request.request.body).toEqual({ password: 'tejas rojas 2027', code: '123456' });
    request.flush(null, { status: 204, statusText: 'x' });
    await settle();
    expect(session.deleted).toHaveBeenCalled();
  });

  it('shows what stands in the way, without a way to delete', async () => {
    await open({ blockers: [{ code: 'only_admin', companyName: 'Techos' }, { code: 'clocked_in', companyName: 'Muros' }] });
    expect(root().textContent).toContain('only administrator of Techos');
    expect(root().textContent).toContain('clocked in at Muros. Clock out first.');
    expect(root().querySelector('input')).toBeNull();
    expect(button('Delete my account')).toBeUndefined();
    button('Check again')!.click();
    await open();
    expect(button('Delete my account')).toBeDefined();
  });

  it('warns that the company closes too', async () => {
    await open({ closingCompanies: ['Techos'] });
    expect(root().textContent).toContain('only person in Techos. Deleting your account also closes the company');
  });

  it('says why nothing was deleted, and stays', async () => {
    await open();
    Object.assign(fixture.componentInstance, { password: 'wrong' });
    fixture.componentInstance.confirming = true;
    const done = fixture.componentInstance.remove();
    http.expectOne('/api/auth/account/delete').flush({ code: 'wrong_password' }, { status: 403, statusText: 'x' });
    await done;
    fixture.detectChanges();
    expect(root().textContent).toContain("That isn't your Loqzen password.");
    expect(session.deleted).not.toHaveBeenCalled();
  });

  it('names each record that will be erased when there is more than one', async () => {
    await open({ records: [{ name: 'Ana', companyName: 'Techos' }, { name: 'Ana B', companyName: 'Obras' }] });
    expect(root().textContent).toContain('Records that will be erased');
    expect(root().textContent).toContain('Ana B (Obras)');
  });
});
