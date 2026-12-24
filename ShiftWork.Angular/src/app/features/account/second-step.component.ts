import { Observable } from 'rxjs';
import { ConfirmService } from 'src/app/shared/confirm/confirm.service';
import { HttpClient } from '@angular/common/http';
import { Component, HostListener, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import qrcode from 'qrcode-generator';
import { firstValueFrom } from 'rxjs';
import { Me, SessionService } from 'src/app/core/services/session.service';
import { accountProblem, problemCode } from 'src/app/core/utils/account-problem';
import { ownPath } from 'src/app/core/utils/own-path';
import { LzButtonDirective } from 'src/app/shared/ui';
import { environment } from 'src/environments/environment';
import { ResendEmailComponent } from './resend-email.component';
import { SignOutComponent } from './sign-out.component';

/** Turns the second step on, moves it to another phone or turns it off. */
@Component({
  selector: 'app-second-step',
  standalone: true,
  imports: [FormsModule, RouterLink, LzButtonDirective, ResendEmailComponent, SignOutComponent],
  templateUrl: './second-step.component.html',
  styleUrls: ['./account.css'],
})
export class SecondStepComponent implements OnInit {
  private readonly confirms = inject(ConfirmService);
  /** They came from a page that needs it, and go back there. */
  next: string | null = null;
  password = '';
  code = '';
  setup: { secret: string; qr: string } | null = null;
  codes: string[] | null = null;
  copied = false;
  sending = false;
  problem = '';

  constructor(private session: SessionService, private http: HttpClient, private route: ActivatedRoute, private router: Router) {}

  get me(): Me | null { return this.session.me; }
  get key(): string { return this.setup?.secret.match(/.{1,4}/g)?.join(' ') ?? ''; }

  async ngOnInit(): Promise<void> {
    this.next = ownPath(this.route.snapshot.queryParamMap.get('next'));
    // Maybe they confirmed their email or turned it on in another page since this one was opened.
    await this.session.reload().catch(() => {});
    if (this.next && this.session.me?.secondStepOn) await this.router.navigateByUrl(this.next);
  }

  start(): Promise<void> {
    return this.run(async () => {
      await this.begin();
      this.password = '';
    });
  }

  confirm(): Promise<void> {
    return this.run(async () => {
      this.codes = (await this.post<{ codes: string[] }>('confirm', { code: this.code.trim() })).codes;
      this.code = '';
      this.setup = null;
    });
  }

  /** Off and on again, with the new phone. */
  move(): Promise<void> {
    return this.run(async () => {
      await this.post('disable', { password: this.password, code: this.code.trim() });
      this.code = '';
      await this.session.reload().catch(() => {});
      await this.begin();
      this.password = '';
    });
  }

  turnOff(): Promise<void> {
    return this.run(async () => {
      await this.post('disable', { password: this.password, code: this.code.trim() });
      await this.session.reload().catch(() => {});
      await this.router.navigateByUrl('/account');
    });
  }

  async copy(): Promise<void> {
    try { await navigator.clipboard.writeText(this.codes!.join('\n')); this.copied = true; } catch { this.copied = false; }
  }

  download(): void {
    const link = document.createElement('a');
    link.href = URL.createObjectURL(new Blob([`Loqzen\n${this.codes!.join('\n')}\n`], { type: 'text/plain' }));
    link.download = 'loqzen-codes.txt';
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 1000);
  }

  async saved(): Promise<void> {
    this.codes = null;
    await this.session.reload().catch(() => {});
    await this.router.navigateByUrl(this.next ?? '/account');
  }

  /** The codes are shown once. */
  canLeave(): boolean | Observable<boolean> {
    return !this.codes || this.confirms.ask({
      message: $localize`:@@account.codes.leave:You won't see these codes again. Leave without saving them?`,
      confirm: $localize`:@@account.codes.leave_yes:Leave without saving`,
      cancel: $localize`:@@account.codes.stay:Stay`,
      danger: true,
    });
  }

  @HostListener('window:beforeunload', ['$event'])
  beforeUnload(event: Event): void { if (this.codes) event.preventDefault(); }

  private async begin(): Promise<void> {
    const { secret, uri } = await this.post<{ secret: string; uri: string }>('start', { password: this.password });
    const qr = qrcode(0, 'M');
    qr.addData(uri);
    qr.make();
    this.setup = { secret, qr: qr.createDataURL(6, 24) };
  }

  private async run(action: () => Promise<void>): Promise<void> {
    if (this.sending) return;
    this.sending = true;
    this.problem = '';
    try {
      await action();
    } catch (error) {
      this.problem = accountProblem(problemCode(error));
    } finally {
      this.sending = false;
    }
  }

  private post<T>(path: string, body: unknown): Promise<T> {
    return firstValueFrom(this.http.post<T>(`${environment.apiUrl}/auth/second-step/${path}`, body));
  }
}
