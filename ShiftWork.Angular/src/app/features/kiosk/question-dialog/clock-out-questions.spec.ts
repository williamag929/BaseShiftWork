import { HttpErrorResponse } from '@angular/common/http';
import { of, throwError } from 'rxjs';
import { askClockOutQuestions, saveClockOutAnswers } from './clock-out-questions';

describe('clock-out questions', () => {
  let kiosk: any;
  let dialog: any;
  let toastr: any;
  const question = { questionId: 1, questionText: 'Hurt?', questionType: 'yes_no', isRequired: true };

  beforeEach(() => {
    kiosk = jasmine.createSpyObj('kiosk', ['getKioskQuestions', 'postKioskAnswers']);
    kiosk.getKioskQuestions.and.returnValue(of([question]));
    kiosk.postKioskAnswers.and.returnValue(of(null));
    dialog = jasmine.createSpyObj('dialog', ['open']);
    dialog.open.and.returnValue({ afterClosed: () => of({ 1: 'No' }) });
    toastr = jasmine.createSpyObj('toastr', ['error', 'warning']);
  });

  const ask = () => {
    let result: unknown = 'nothing yet';
    askClockOutQuestions(kiosk, dialog, toastr, 'c1').subscribe({ next: r => result = r, error: () => result = 'failed' });
    return result;
  };

  it('cannot be left by Escape or a click outside', () => {
    expect(ask()).toEqual({ 1: 'No' });
    expect(dialog.open.calls.mostRecent().args[1].disableClose).toBeTrue();
  });

  it('clocks out without them when they cannot be loaded, and says so', () => {
    kiosk.getKioskQuestions.and.returnValue(throwError(() => new Error('offline')));
    expect(ask()).toEqual({});
    expect(toastr.warning).toHaveBeenCalled();
  });

  it('does not clock out when the person cancels', () => {
    dialog.open.and.returnValue({ afterClosed: () => of(undefined) });
    expect(ask()).toBeNull();
  });

  it('sends nothing when there is no answer', () => {
    saveClockOutAnswers(kiosk, toastr, 'p1', {});
    expect(kiosk.postKioskAnswers).not.toHaveBeenCalled();
  });

  for (const [status, words] of [[404, 'add or edit punches'], [0, 'tell your supervisor']] as const) {
    it(`says that the answers were not saved (${status})`, () => {
      kiosk.postKioskAnswers.and.returnValue(throwError(() => new HttpErrorResponse({ status })));
      saveClockOutAnswers(kiosk, toastr, 'p1', { 1: 'No' });
      expect(toastr.error.calls.mostRecent().args[0]).toContain(words);
    });
  }
});
