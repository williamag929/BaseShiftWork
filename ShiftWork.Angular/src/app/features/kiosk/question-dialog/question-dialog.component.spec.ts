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

  it('does not take spaces for an answer', () => {
    const radios = page().querySelectorAll<HTMLInputElement>('input[type=radio]');
    radios[1].click();
    radios[3].click();
    fixture.componentInstance.form.patchValue({ 3: '   ' });

    fixture.componentInstance.onSubmit();

    expect(close).toHaveBeenCalledWith({ 1: 'No', 2: 'Lift' });
    fixture.componentInstance.form.patchValue({ 2: '  ' });
    expect(fixture.componentInstance.form.valid).toBeFalse();
  });

  it('can be left on purpose, without answers', () => {
    page().querySelector<HTMLButtonElement>('[data-cancel]')!.click();
    expect(close).toHaveBeenCalledWith();
  });

  it('does not wait for a required question of a type it cannot ask', () => {
    const data = TestBed.inject(MAT_DIALOG_DATA) as { questions: any[] };
    data.questions.length = 0;
    data.questions.push({ questionId: 9, questionText: 'Rate it', questionType: 'rating', isRequired: true });

    expect(TestBed.createComponent(QuestionDialogComponent).componentInstance.form.valid).toBeTrue();
  });

  it('does not wait for a required question that offers nothing to choose', () => {
    const data = TestBed.inject(MAT_DIALOG_DATA) as { questions: any[] };
    data.questions.length = 0;
    data.questions.push({ questionId: 9, questionText: 'Which one?', questionType: 'multiple_choice', isRequired: true });

    expect(TestBed.createComponent(QuestionDialogComponent).componentInstance.form.valid).toBeTrue();
  });
});
