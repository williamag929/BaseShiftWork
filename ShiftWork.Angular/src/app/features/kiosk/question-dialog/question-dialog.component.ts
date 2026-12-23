import { Component, Inject } from '@angular/core';
import { MatDialogRef, MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';
import { AbstractControl, FormBuilder, FormGroup, ValidationErrors, ReactiveFormsModule } from '@angular/forms';
import { KioskQuestion } from '../core/models/kiosk-question.model';
import { CommonModule } from '@angular/common';
import { MatRadioModule } from '@angular/material/radio';
import { MatButtonModule } from '@angular/material/button';

const answered = (control: AbstractControl): ValidationErrors | null =>
  String(control.value ?? '').trim() ? null : { required: true };

/** A choice question stored without choices offers nothing, so it can't be asked for. */
const answerable = (q: KioskQuestion): boolean =>
  q.questionType === 'yes_no' || q.questionType === 'text' || (q.questionType === 'multiple_choice' && !!q.options?.length);

@Component({
  selector: 'app-question-dialog',
  templateUrl: './question-dialog.component.html',
  styleUrls: ['./question-dialog.component.css'],
  standalone: true,
  imports: [
    CommonModule,
    MatDialogModule,
    MatRadioModule,
    MatButtonModule,
    ReactiveFormsModule
  ]
})
export class QuestionDialogComponent {
  form: FormGroup;
  questions: KioskQuestion[];

  constructor(
    public dialogRef: MatDialogRef<QuestionDialogComponent>,
    @Inject(MAT_DIALOG_DATA) public data: { questions: KioskQuestion[] },
    private fb: FormBuilder
  ) {
    this.questions = data.questions;
    const group: any = {};
    this.questions.forEach(q => {
      group[q.questionId] = ['', q.isRequired && answerable(q) ? answered : null];
    });
    this.form = this.fb.group(group);
  }

  onSubmit(): void {
    if (this.form.valid) {
      const given = Object.entries<string>(this.form.value).filter(([, answer]) => answer?.trim());
      this.dialogRef.close(Object.fromEntries(given));
    }
  }
}
