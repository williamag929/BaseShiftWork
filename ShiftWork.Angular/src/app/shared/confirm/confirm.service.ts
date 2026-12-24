import { ApplicationRef, EnvironmentInjector, Injectable, createComponent, inject } from '@angular/core';
import { Observable, of } from 'rxjs';
import { ConfirmDialogComponent, ConfirmRequest } from './confirm-dialog.component';

export type { ConfirmRequest };

/** Asks inside the app what window.confirm used to ask. */
@Injectable({ providedIn: 'root' })
export class ConfirmService {
  private readonly app = inject(ApplicationRef);
  private readonly injector = inject(EnvironmentInjector);
  private open = false;

  /** Asks as soon as it is called. A second question while one is open is answered "no". */
  ask(request: ConfirmRequest): Observable<boolean> {
    if (this.open) return of(false);
    this.open = true;
    const opener = document.activeElement as HTMLElement | null;
    const view = createComponent(ConfirmDialogComponent, { environmentInjector: this.injector });
    view.setInput('request', request);
    let answer: boolean | undefined;
    const waiting = new Set<(yes: boolean) => void>();
    view.instance.answered.subscribe((yes) => {
      answer = yes;
      this.open = false;
      this.app.detachView(view.hostView);
      view.destroy();
      opener?.focus();
      waiting.forEach((tell) => tell(yes));
    });
    document.body.appendChild(view.location.nativeElement);
    this.app.attachView(view.hostView);
    view.changeDetectorRef.detectChanges();
    return new Observable<boolean>((subscriber) => {
      const tell = (yes: boolean) => { subscriber.next(yes); subscriber.complete(); };
      if (answer === undefined) waiting.add(tell);
      else tell(answer);
      return () => waiting.delete(tell);
    });
  }
}
