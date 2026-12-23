import { TestBed } from '@angular/core/testing';
import { HttpClientTestingModule, HttpTestingController } from '@angular/common/http/testing';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { NoopAnimationsModule } from '@angular/platform-browser/animations';
import { AdminPasswordDialogComponent } from './admin-password-dialog.component';

describe('AdminPasswordDialogComponent', () => {
  function verify(answer: object, status = 200) {
    TestBed.configureTestingModule({
      imports: [AdminPasswordDialogComponent, HttpClientTestingModule, NoopAnimationsModule],
      providers: [
        { provide: MatDialogRef, useValue: jasmine.createSpyObj('MatDialogRef', ['close']) },
        { provide: MAT_DIALOG_DATA, useValue: { companyId: 'c1' } },
      ],
    });
    const component = TestBed.createComponent(AdminPasswordDialogComponent).componentInstance;
    component.password = 'guess-1';
    component.onVerify();
    TestBed.inject(HttpTestingController).expectOne(r => r.url.endsWith('/kiosk/c1/verify-admin-password'))
      .flush(answer, { status, statusText: String(status) });
    return component.errorMessage;
  }

  it('sends an administrator to Company Settings when no password is set', () => {
    expect(verify({ verified: false, reason: 'not_set' })).toContain('Company Settings');
  });

  it('asks to wait after too many wrong passwords', () => {
    expect(verify({ verified: false, reason: 'too_many' }, 429)).toContain('15 minutes');
  });
});
