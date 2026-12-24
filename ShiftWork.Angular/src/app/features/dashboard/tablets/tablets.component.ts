import { DayTimePipe, TimePipe } from 'src/app/shared/times';
import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import { CommonModule } from '@angular/common';
import { Component, OnDestroy, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Store } from '@ngrx/store';
import { ToastrService } from 'ngx-toastr';
import { Subscription, distinctUntilChanged, filter, map } from 'rxjs';
import { KioskDevice, KioskDeviceCode, KioskDeviceService } from 'src/app/core/services/kiosk-device.service';
import { LzButtonDirective, LzPageHeaderComponent, LzStatusChipComponent, LzTone } from 'src/app/shared/ui';
import { AppState } from 'src/app/store/app.state';
import { selectActiveCompany } from 'src/app/store/company/company.selectors';

@Component({
  selector: 'app-tablets',
  standalone: true,
  imports: [DayTimePipe, TimePipe, CommonModule, FormsModule, LzButtonDirective, LzPageHeaderComponent, LzStatusChipComponent],
  templateUrl: './tablets.component.html',
})
export class TabletsComponent implements OnInit, OnDestroy {
  private readonly confirms = inject(ConfirmService);
  devices: KioskDevice[] = [];
  required = false;
  loading = true;
  busy = false;
  name = '';
  newCode: (KioskDeviceCode & { name: string }) | null = null;

  readonly title = $localize`:@@tablets.title:Tablets`;
  readonly subtitle = $localize`:@@tablets.subtitle:Clock-in tablets of your company`;

  private companyId = '';
  private subscription = new Subscription();

  constructor(
    private api: KioskDeviceService,
    private store: Store<AppState>,
    private toastr: ToastrService
  ) {}

  ngOnInit(): void {
    this.subscription = this.store.select(selectActiveCompany).pipe(
      map((company: any) => company?.companyId as string | undefined),
      filter((id): id is string => !!id),
      distinctUntilChanged()
    ).subscribe(id => {
      this.companyId = id;
      this.newCode = null;
      this.devices = [];
      this.required = false;
      this.load();
    });
  }

  ngOnDestroy(): void {
    this.subscription.unsubscribe();
  }

  load(): void {
    const companyId = this.companyId;
    this.loading = true;
    this.api.list(companyId).subscribe({
      next: devices => {
        if (companyId !== this.companyId) return;
        this.devices = devices;
        this.loading = false;
      },
      error: () => {
        this.loading = false;
        this.toastr.error($localize`:@@tablets.load_failed:Could not load the tablets.`);
      },
    });
    this.api.getRequireKey(companyId).subscribe({
      next: setting => {
        if (companyId === this.companyId) this.required = setting.required;
      },
      error: () => undefined,
    });
  }

  add(): void {
    const name = this.name.trim();
    if (!name || this.busy) return;
    this.busy = true;
    this.api.create(this.companyId, name).subscribe({
      next: code => {
        this.busy = false;
        this.name = '';
        this.newCode = { ...code, name };
        this.load();
      },
      error: () => {
        this.busy = false;
        this.toastr.error($localize`:@@tablets.add_failed:Could not add the tablet.`);
      },
    });
  }

  switchOff(device: KioskDevice): void {
    const question = $localize`:@@tablets.switch_off_confirm:Switch off “${device.name}:name:”? It stops working at once and needs a new code to work again.`;
    const companyId = this.companyId;
    this.confirms.ask({
      message: question,
      confirm: $localize`:@@tablets.switch_off_yes:Switch off tablet`,
      danger: true,
    }).subscribe((yes) => {
      if (yes) this.sendSwitchOff(companyId, device);
    });
  }

  private sendSwitchOff(companyId: string, device: KioskDevice): void {
    this.api.switchOff(companyId, device.kioskDeviceId).subscribe({
      next: () => {
        if (this.newCode?.kioskDeviceId === device.kioskDeviceId) this.newCode = null;
        this.load();
      },
      error: () => this.toastr.error($localize`:@@tablets.switch_off_failed:Could not switch off the tablet.`),
    });
  }

  setRequired(required: boolean): void {
    const question = $localize`:@@tablets.require_confirm:Tablets that are not activated can’t send punches until they get a code, and punches older than 7 days are not accepted. Continue?`;
    if (!required) {
      this.sendRequired(this.companyId, required);
      return;
    }
    const companyId = this.companyId;
    this.confirms.ask({ message: question, confirm: $localize`:@@tablets.require_yes:Require activation` }).subscribe((yes) => {
      if (yes) this.sendRequired(companyId, required);
    });
  }

  private sendRequired(companyId: string, required: boolean): void {
    this.api.setRequireKey(companyId, required).subscribe({
      next: () => (this.required = required),
      error: () => this.toastr.error($localize`:@@tablets.require_failed:Could not save the change.`),
    });
  }

  /** A tablet may hold punches it could not send, and the server takes them for 7 days only. */
  notSeenLately(device: KioskDevice): boolean {
    const seen = Date.parse(device.lastSeenAt ?? device.activatedAt ?? device.createdAt);
    return device.status === 'active' && Date.now() - seen > 3 * 24 * 60 * 60 * 1000;
  }

  statusLabel(status: KioskDevice['status']): string {
    switch (status) {
      case 'active': return $localize`:@@tablets.status.active:Active`;
      case 'pending': return $localize`:@@tablets.status.pending:Waiting for its code`;
      case 'expired': return $localize`:@@tablets.status.expired:Code expired`;
      default: return $localize`:@@tablets.status.off:Switched off`;
    }
  }

  statusTone(status: KioskDevice['status']): LzTone {
    return status === 'active' ? 'success' : status === 'pending' ? 'info' : 'neutral';
  }
}
