import { Component, Input, Output, EventEmitter, LOCALE_ID, inject } from '@angular/core';
import { CommonModule, formatDate, formatNumber } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ReplacementCandidate } from 'src/app/core/models/replacement-candidate.model';
import { ShiftConflict, ShiftOfferAnswer } from 'src/app/core/models/replacement-request.model';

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
    const number = (n: number | null | undefined) => (n == null ? '' : formatNumber(n, this.locale));
    const hours = number(c.hours);
    const limit = number(c.limit);
    const name = c.name ?? '';
    // A calendar day, so it is read without moving it to the zone of the browser.
    const date = c.date ? formatDate(c.date.slice(0, 10), 'mediumDate', this.locale) : '';
    switch (c.code) {
      case 'overlap': return $localize`:@@replacement.why_overlap:Has another shift at those hours`;
      case 'rest': return $localize`:@@replacement.why_rest:Less than ${limit}:LIMIT: h of rest since the shift before`;
      case 'daily_max': return $localize`:@@replacement.why_daily_max:Over ${limit}:LIMIT: h in one day`;
      case 'away': return $localize`:@@replacement.why_away:Has time off or is out sick that day`;
      case 'credential': return $localize`:@@replacement.why_credential:${name}:NAME: expired on ${date}:DATE:`;
      case 'inactive': return $localize`:@@replacement.why_inactive:Is no longer active`;
      case 'overtime': return $localize`:@@replacement.why_overtime:${hours}:HOURS: h that week: overtime starts at ${limit}:LIMIT:`;
      case 'weekly_max': return $localize`:@@replacement.why_weekly_max:${hours}:HOURS: h that week: the company's most is ${limit}:LIMIT:`;
      case 'consecutive': return $localize`:@@replacement.why_consecutive:Over ${limit}:LIMIT: days in a row`;
      case 'unknown_person': return $localize`:@@replacement.why_unknown_person:Isn't in this company any more`;
      default: return c.code;
    }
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
