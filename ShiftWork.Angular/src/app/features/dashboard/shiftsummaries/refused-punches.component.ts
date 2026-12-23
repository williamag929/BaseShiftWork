import { CommonModule } from '@angular/common';
import { Component, Input, OnChanges } from '@angular/core';
import { ToastrService } from 'ngx-toastr';
import { KioskDeviceService, RefusedPunch } from 'src/app/core/services/kiosk-device.service';
import { PermissionService } from 'src/app/core/services/permission.service';
import { LzButtonDirective } from 'src/app/shared/ui';

/** Tablet punches the server did not accept: they are not in the hours until somebody adds them. */
@Component({
  selector: 'app-refused-punches',
  standalone: true,
  imports: [CommonModule, LzButtonDirective],
  templateUrl: './refused-punches.component.html',
})
export class RefusedPunchesComponent implements OnChanges {
  @Input({ required: true }) companyId = '';
  punches: RefusedPunch[] = [];

  constructor(
    private api: KioskDeviceService,
    private permissions: PermissionService,
    private toastr: ToastrService
  ) {}

  get canReview(): boolean {
    return this.permissions.hasPermission('shift-events.update');
  }

  ngOnChanges(): void {
    const companyId = this.companyId;
    this.punches = [];
    this.api.refusedPunches(companyId).subscribe({
      next: punches => {
        if (companyId === this.companyId) this.punches = punches;
      },
      error: () => undefined,
    });
  }

  review(punch: RefusedPunch): void {
    this.api.markReviewed(this.companyId, punch.kioskRefusedPunchId).subscribe({
      next: () => (this.punches = this.punches.filter(p => p !== punch)),
      error: () => this.toastr.error($localize`:@@refused_punches.review_failed:Could not save the change.`),
    });
  }

  typeLabel(type: string): string {
    return type.toLowerCase() === 'clockin'
      ? $localize`:@@refused_punches.in:Clock in`
      : $localize`:@@refused_punches.out:Clock out`;
  }

  reasonLabel(reason: string): string {
    switch (reason) {
      case 'wrong_pin': return $localize`:@@refused_punches.wrong_pin:Wrong PIN`;
      case 'no_pin': return $localize`:@@refused_punches.no_pin:This person has no PIN`;
      case 'missing_pin': return $localize`:@@refused_punches.missing_pin:No PIN was entered`;
      case 'too_many_attempts': return $localize`:@@refused_punches.too_many:Too many wrong PINs`;
      case 'too_old': return $localize`:@@refused_punches.too_old:Arrived more than 7 days late`;
      case 'unknown_site': return $localize`:@@refused_punches.unknown_site:The site no longer exists`;
      default: return reason;
    }
  }
}
