import { DayTimePipe } from 'src/app/shared/times';
import { AsyncPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { SessionService } from 'src/app/core/services/session.service';
import { accountProblem, passwordProblem, problemCode } from 'src/app/core/utils/account-problem';
import { LzButtonDirective } from 'src/app/shared/ui';
import { environment } from 'src/environments/environment';
import { ResendEmailComponent } from './resend-email.component';
import { SignOutComponent } from './sign-out.component';

interface Device { sessionId: string; client: string; device?: string | null; createdAt: string; lastUsedAt: string; current: boolean; }

/** What belongs to the person and not to a company: password, second step and devices. */
@Component({
  selector: 'app-account',
  standalone: true,
  imports: [DayTimePipe, AsyncPipe, FormsModule, RouterLink, LzButtonDirective, ResendEmailComponent, SignOutComponent],
  templateUrl: './account.component.html',
  styleUrls: ['./account.css'],
})
export class AccountComponent implements OnInit {
  readonly me$ = this.session.me$;
  devices: Device[] | null = null;
  devicesProblem = '';
  current = '';
  password = '';
  repeated = '';
  show = false;
  saving = false;
  saved = false;
  problem = '';
  ending = false;

  constructor(private session: SessionService, private http: HttpClient) {}

  get others(): Device[] { return this.devices?.filter((d) => !d.current) ?? []; }

  ngOnInit(): Promise<void> { return this.load(); }

  async load(): Promise<void> {
    this.devicesProblem = '';
    try {
      this.devices = await firstValueFrom(this.http.get<Device[]>(this.api('sessions')));
    } catch (error) {
      this.devicesProblem = accountProblem(problemCode(error));
    }
  }

  async changePassword(): Promise<void> {
    if (this.saving) return;
    this.saved = false;
    this.problem = passwordProblem(this.password, this.repeated);
    if (this.problem) return;
    this.saving = true;
    try {
      await firstValueFrom(this.http.post(this.api('password/change'), { current: this.current, password: this.password }));
      this.current = this.password = this.repeated = '';
      this.saved = true;
      await this.load();
    } catch (error) {
      this.problem = accountProblem(problemCode(error));
    } finally {
      this.saving = false;
    }
  }

  /** One by one, because ending all of them would end this one too. */
  async signOut(devices: Device[]): Promise<void> {
    if (this.ending) return;
    this.ending = true;
    let problem = '';
    for (const device of devices) {
      try {
        await firstValueFrom(this.http.delete(this.api(`sessions/${device.sessionId}`)));
      } catch (error) {
        if (problemCode(error) !== 'session_not_found') problem = accountProblem(problemCode(error));
      }
    }
    await this.load();
    this.devicesProblem ||= problem;
    this.ending = false;
  }

  deviceName(device: Device): string {
    return device.device || (device.client === 'web' ? $localize`:@@account.devices.web:Web browser` : $localize`:@@account.devices.phone:Phone`);
  }

  signOutOf(device: Device): string { return $localize`:@@account.devices.sign_out_of:Sign out of ${this.deviceName(device)}:device:`; }

  private api(path: string): string { return `${environment.apiUrl}/auth/${path}`; }
}
