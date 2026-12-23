import { TestBed } from '@angular/core/testing';
import { HttpClientTestingModule, HttpTestingController } from '@angular/common/http/testing';
import { ProcoreService } from './procore.service';

describe('ProcoreService', () => {
  it('keeps the reason the server gives for not saving', () => {
    TestBed.configureTestingModule({ imports: [HttpClientTestingModule] });
    let code: string | undefined;

    TestBed.inject(ProcoreService).saveConnection('c1', { enabled: true, autoPushOnSubmit: true, timesheetSyncEnabled: false })
      .subscribe({ error: e => code = e?.error?.code });
    TestBed.inject(HttpTestingController).expectOne(r => r.method === 'PUT')
      .flush({ code: 'secret_needed' }, { status: 400, statusText: 'Bad Request' });

    expect(code).toBe('secret_needed');
  });
});
