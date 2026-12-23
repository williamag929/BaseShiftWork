import { ComponentFixture, TestBed } from '@angular/core/testing';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { NoopAnimationsModule } from '@angular/platform-browser/animations';
import { QuestionDialogComponent } from './question-dialog.component';

describe('QuestionDialogComponent', () => {
  let fixture: ComponentFixture<QuestionDialogComponent>;
  let close: jasmine.Spy;
  const page = () => fixture.nativeElement as HTMLElement;

  beforeEach(() => {
    close = jasmine.createSpy('close');
    const questions = [
      { questionId: 1, questionText: 'Were you hurt today?', questionType: 'yes_no', isRequired: true },
      { questionId: 2, questionText: 'Which tool did you use?', questionType: 'multiple_choice', options: ['Ladder', 'Lift'], isRequired: true },
      { questionId: 3, questionText: 'Anything else?', questionType: 'text', isRequired: false }
    ];
    TestBed.configureTestingModule({
      imports: [QuestionDialogComponent, NoopAnimationsModule],
      providers: [{ provide: MatDialogRef, useValue: { close } }, { provide: MAT_DIALOG_DATA, useValue: { questions } }]
    });
    fixture = TestBed.createComponent(QuestionDialogComponent);
    fixture.detectChanges();
  });

  it('asks each question in its own way and keeps each answer apart', () => {
    expect(Array.from(page().querySelectorAll('mat-radio-button')).map(b => b.textContent!.trim())).toEqual(['Yes', 'No', 'Ladder', 'Lift']);
    expect(page().querySelectorAll('textarea').length).toBe(1);
    const radios = page().querySelectorAll<HTMLInputElement>('input[type=radio]');
    radios[1].click();
    fixture.componentInstance.onSubmit();
    expect(close).not.toHaveBeenCalled();
    radios[3].click();

    fixture.componentInstance.onSubmit();

    // The question left empty is not sent.
    expect(close).toHaveBeenCalledWith({ 1: 'No', 2: 'Lift' });
  });
});
