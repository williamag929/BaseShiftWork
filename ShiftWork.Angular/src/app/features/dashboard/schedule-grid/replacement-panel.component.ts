import { Component, Input, Output, EventEmitter, LOCALE_ID, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ReplacementCandidate } from 'src/app/core/models/replacement-candidate.model';
import { ShiftConflict, ShiftOfferAnswer } from 'src/app/core/models/replacement-request.model';
import { whyText } from './why-text';

@Component({
  selector: 'app-replacement-panel',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './replacement-panel.component.html',
  styleUrls: ['./replacement-panel.component.css']
})
export class ReplacementPanelComponent {
  @Input() candidates: ReplacementCandidate[] = [];
  @Input() loading: boolean = false;
  @Input() answers: ShiftOfferAnswer[] = [];
  @Input() message = '';
  @Input() busy = false;
  @Output() close = new EventEmitter<void>();
  @Output() offer = new EventEmitter<{ personIds: number[]; channel: 'push' | 'sms' | 'email' }>();
  @Output() assign = new EventEmitter<number>();

  selectedChannel: 'push' | 'sms' | 'email' = 'push';

  picked = new Set<number>();

  readonly answerText: Record<ShiftOfferAnswer['answer'], string> = {
    waiting: $localize`:@@replacement.answer_waiting:No answer yet`,
    accepted: $localize`:@@replacement.answer_accepted:Took it`,
    declined: $localize`:@@replacement.answer_declined:Said no`,
    asked: $localize`:@@replacement.answer_asked:Said yes, waiting for you`,
    changed: $localize`:@@replacement.answer_changed:The shift changed: ask again`,
    closed: $localize`:@@replacement.answer_closed:No longer open`,
    cannot: $localize`:@@replacement.answer_cannot:Their role cannot answer`,
  };

  private readonly locale = inject(LOCALE_ID);

  whyText(c: ShiftConflict): string {
    return whyText(c, this.locale);
  }

  onClose(): void {
    this.close.emit();
  }

  toggle(personId: number): void {
    if (!this.picked.delete(personId)) this.picked.add(personId);
  }

  onSend(): void {
    this.offer.emit({ personIds: [...this.picked].sort((a, b) => a - b), channel: this.selectedChannel });
  }

  onAssign(personId: number): void {
    this.assign.emit(personId);
  }
}
