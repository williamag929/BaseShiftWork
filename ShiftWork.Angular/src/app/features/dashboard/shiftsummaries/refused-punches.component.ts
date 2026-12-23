import { CommonModule } from '@angular/common';
import { Component, Input, OnChanges } from '@angular/core';
import { ToastrService } from 'ngx-toastr';
import { KioskDeviceService, RefusedPunch } from 'src/app/core/services/kiosk-device.service';
import { PermissionService } from 'src/app/core/services/permission.service';
import { LzButtonDirective } from 'src/app/shared/ui';

const PAGE = 20;

/** Phone and tablet punches the server did not accept: they are not in the hours until somebody adds them. */
@Component({
  selector: 'app-refused-punches',
  standalone: true,
  imports: [CommonModule, LzButtonDirective],
  templateUrl: './refused-punches.component.html',
})
export class RefusedPunchesComponent implements OnChanges {
  @Input({ required: true }) companyId = '';
  punches: RefusedPunch[] = [];
  total = 0;
  private page = 1;
  /** The punch whose hours the server only saves after a yes. */
  doubt: { id: number; code: string } | null = null;

  constructor(
    private api: KioskDeviceService,
    private permissions: PermissionService,
    private toastr: ToastrService
  ) {}

  get canReview(): boolean {
    return this.permissions.hasPermission('shift-events.update');
  }

  ngOnChanges(): void {
    this.punches = [];
    this.total = 0;
    this.load(1);
  }

  get hasMore(): boolean {
    return this.punches.length < this.total;
  }

  more(): void {
    this.load(this.page + 1);
  }

  review(punch: RefusedPunch): void {
    this.api.markReviewed(this.companyId, punch.kioskRefusedPunchId).subscribe({
      next: () => this.remove(punch),
      error: () => this.toastr.error($localize`:@@refused_punches.review_failed:Could not save the change.`),
    });
  }

  accept(punch: RefusedPunch, confirmed = false): void {
    this.doubt = null;
    const reason = punch.source === 'phone'
      ? $localize`:@@refused_punches.accepted_phone_reason:Accepted phone punch`
      : $localize`:@@refused_punches.accepted_reason:Accepted tablet punch`;
    const id = punch.kioskRefusedPunchId;
    const sent = confirmed
      ? this.api.acceptRefused(this.companyId, id, reason, true)
      : this.api.acceptRefused(this.companyId, id, reason);
    sent.subscribe({
      next: () => this.remove(punch),
      error: (error: { error?: { code?: string } }) => {
        const code = error.error?.code;
        if (code === 'long' || code === 'overnight') this.doubt = { id, code };
        else this.toastr.error(this.acceptProblem(code));
      },
    });
  }

  private acceptProblem(code?: string): string {
    switch (code) {
      case 'future': return $localize`:@@refused_punches.accept_future:Its time is in the future. Add the right time to the day instead.`;
      case 'overlap': return $localize`:@@refused_punches.accept_overlap:The person already has hours at that time.`;
      case 'done': return $localize`:@@refused_punches.accept_done:Someone already handled this punch.`;
      default: return $localize`:@@refused_punches.review_failed:Could not save the change.`;
    }
  }

  // The next pages shift up as punches leave, so the page asked for is counted from what is on screen.
  private remove(punch: RefusedPunch): void {
    this.punches = this.punches.filter(p => p !== punch);
    this.total--;
    this.page = Math.floor(this.punches.length / PAGE);
    if (!this.punches.length && this.total > 0) this.load(1);
  }

  private load(page: number): void {
    const companyId = this.companyId;
    this.api.refusedPunches(companyId, page).subscribe({
      next: ({ items, total }) => {
        if (companyId !== this.companyId) return;
        const known = new Set(this.punches.map(p => p.kioskRefusedPunchId));
        this.punches = [...this.punches, ...items.filter(p => !known.has(p.kioskRefusedPunchId))];
        this.page = page;
        this.total = total;
      },
      error: () => undefined,
    });
  }

  typeLabel(type: string): string {
    switch (type.toLowerCase()) {
      case 'clockin': return $localize`:@@refused_punches.in:Clock in`;
      case 'break_start': return $localize`:@@refused_punches.break_start:Break starts`;
      case 'break_end': return $localize`:@@refused_punches.break_end:Break ends`;
      default: return $localize`:@@refused_punches.out:Clock out`;
    }
  }

  reasonLabel(reason: string): string {
    switch (reason) {
      case 'wrong_pin': return $localize`:@@refused_punches.wrong_pin:Wrong PIN`;
      case 'no_pin': return $localize`:@@refused_punches.no_pin:This person has no PIN`;
      case 'missing_pin': return $localize`:@@refused_punches.missing_pin:No PIN was entered`;
      case 'pin_changed': return $localize`:@@refused_punches.pin_changed:Their PIN was changed after this punch`;
      case 'unverifiable': return $localize`:@@refused_punches.unverifiable:The PIN could not be checked`;
      case 'future': return $localize`:@@refused_punches.future:Its time is in the future`;
      case 'break_late': return $localize`:@@refused_punches.break_late:Break sent after it was taken`;
      case 'too_old': return $localize`:@@refused_punches.too_old:Arrived more than 7 days late`;
      case 'unknown_site': return $localize`:@@refused_punches.unknown_site:The site no longer exists`;
      case 'unknown_tag': return $localize`:@@refused_punches.unknown_tag:The tag is not linked to a site`;
      case 'nfc_required': return $localize`:@@refused_punches.nfc_required:The site asks for its NFC tag`;
      case 'no_permission': return $localize`:@@refused_punches.no_permission:No permission to clock in or out`;
      case 'inactive': return $localize`:@@refused_punches.inactive:The person is not active`;
      case 'already_in': return $localize`:@@refused_punches.already_in:Was already clocked in`;
      case 'not_in': return $localize`:@@refused_punches.not_in:Was not clocked in`;
      default: return reason;
    }
  }
}
