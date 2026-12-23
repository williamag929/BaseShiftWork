import { HttpErrorResponse } from '@angular/common/http';
import { MatDialog } from '@angular/material/dialog';
import { ToastrService } from 'ngx-toastr';
import { Observable, catchError, map, of, switchMap } from 'rxjs';
import { KioskService } from '../core/services/kiosk.service';
import { QuestionDialogComponent } from './question-dialog.component';

export type ClockOutAnswers = { [questionId: string]: string };

/** The answers to go on with, or null when the person chose not to clock out. */
export function askClockOutQuestions(kiosk: KioskService, dialog: MatDialog, toastr: ToastrService, companyId: string): Observable<ClockOutAnswers | null> {
  return kiosk.getKioskQuestions(companyId).pipe(
    // Nobody stays on the clock because a question didn't load.
    catchError(() => {
      toastr.warning($localize`:@@kiosk_questions.not_loaded:The questions couldn't be loaded. Clocking out without them.`);
      return of([]);
    }),
    switchMap(questions => questions.length
      ? dialog.open(QuestionDialogComponent, { width: '400px', disableClose: true, data: { questions } }).afterClosed()
      : of({})),
    map(answers => (answers as ClockOutAnswers | undefined) ?? null));
}

export function saveClockOutAnswers(kiosk: KioskService, toastr: ToastrService, shiftEventId: string, answers: ClockOutAnswers): void {
  const rows = Object.keys(answers).map(key => ({
    kioskAnswerId: 0, shiftEventId, kioskQuestionId: parseInt(key, 10), answerText: answers[key]
  }));
  if (!rows.length) return;

  kiosk.postKioskAnswers(rows).subscribe({
    error: (e: HttpErrorResponse) => toastr.error(e.status === 404
      ? $localize`:@@kiosk_questions.not_allowed:The answers weren't saved. Only the employee, or a role that can add or edit punches, can save them.`
      : $localize`:@@kiosk_questions.not_saved:The answers weren't saved. Please tell your supervisor.`)
  });
}
