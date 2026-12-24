import { TestBed, fakeAsync, flush, tick } from '@angular/core/testing';
import { NoopAnimationsModule } from '@angular/platform-browser/animations';
import { ToastrModule, ToastrService } from 'ngx-toastr';

describe('toasts', () => {
  beforeEach(() => TestBed.configureTestingModule({
    imports: [NoopAnimationsModule, ToastrModule.forRoot({ positionClass: 'toast-bottom-right' })],
  }));

  it('are drawn over the page, where people look, and keep their lines', fakeAsync(() => {
    TestBed.inject(ToastrService).error('one\ntwo');
    tick(1);
    const container = document.querySelector('.toast-container') as HTMLElement;
    const message = container.querySelector('.toast-message') as HTMLElement;

    expect(getComputedStyle(container).position).toBe('fixed');
    expect(getComputedStyle(message).whiteSpace).toBe('pre-line');

    TestBed.inject(ToastrService).clear();
    flush();
    container.remove();
  }));
});
