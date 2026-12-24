import { AfterViewInit, Component, ElementRef, EventEmitter, Input, Output, ViewChild } from '@angular/core';
import { LzButtonDirective } from '../ui/button/lz-button.directive';

export interface ConfirmRequest {
  message: string;
  /** The verb of what will happen, never "OK". */
  confirm: string;
  cancel?: string;
  danger?: boolean;
}

let next = 0;

@Component({
  selector: 'app-confirm-dialog',
  standalone: true,
  imports: [LzButtonDirective],
  template: `
    <dialog #dialog class="m-auto max-h-[90vh] w-[calc(100%-32px)] max-w-md overflow-y-auto rounded-dialog border-0 bg-paper p-5 text-ink shadow-overlay"
      role="alertdialog" [attr.aria-labelledby]="id" (cancel)="refuse($event)" (close)="answer(false)" (keydown)="keep($event)">
      <p [id]="id" class="m-0 whitespace-pre-line text-[15px]">{{ request.message }}</p>
      <div class="mt-5 flex flex-wrap justify-end gap-2">
        <button lzButton type="button" data-answer="no" autofocus (click)="answer(false)">{{ request.cancel || cancelLabel }}</button>
        <button lzButton type="button" data-answer="yes" [variant]="request.danger ? 'danger' : 'primary'" (click)="answer(true)">{{ request.confirm }}</button>
      </div>
    </dialog>
  `,
  // The build drops Tailwind's backdrop: colour when it has transparency.
  styles: 'dialog::backdrop { background: color-mix(in srgb, var(--lz-ink) 50%, transparent); }',
})
export class ConfirmDialogComponent implements AfterViewInit {
  @Input({ required: true }) request!: ConfirmRequest;
  @Output() answered = new EventEmitter<boolean>();
  @ViewChild('dialog', { static: true }) dialog!: ElementRef<HTMLDialogElement>;

  readonly id = `confirm-dialog-${next++}`;
  readonly cancelLabel = $localize`:@@common.cancel:Cancel`;
  private done = false;

  ngAfterViewInit(): void {
    this.dialog.nativeElement.showModal();
  }

  refuse(event: Event): void {
    event.preventDefault();
    this.answer(false);
  }

  /** The screen underneath listens for Escape too. */
  keep(event: KeyboardEvent): void {
    if (event.key === 'Escape') event.stopPropagation();
  }

  answer(yes: boolean): void {
    if (this.done) return;
    this.done = true;
    this.dialog.nativeElement.close();
    this.answered.emit(yes);
  }
}
