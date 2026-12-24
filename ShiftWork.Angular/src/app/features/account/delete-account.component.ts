import { HttpClient } from '@angular/common/http';
import { Component, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { SessionService } from 'src/app/core/services/session.service';
import { accountProblem, problemCode } from 'src/app/core/utils/account-problem';
import { LzButtonDirective } from 'src/app/shared/ui';
import { environment } from 'src/environments/environment';
import { DeletionFactsComponent } from './deletion-facts.component';

interface Preview {
  secondStepOn: boolean; companies: string[]; closingCompanies: string[];
  blockers: { code: 'clocked_in' | 'only_admin'; companyName: string }[];
  records?: { name: string; companyName: string }[];
}

/** Deletes the signed-in account. Open to everybody, whatever their permissions. */
@Component({
  selector: 'app-delete-account',
  standalone: true,
  imports: [FormsModule, RouterLink, LzButtonDirective, DeletionFactsComponent],
  templateUrl: './delete-account.component.html',
  styleUrls: ['./account.css'],
})
export class DeleteAccountComponent implements OnInit {
  preview: Preview | null = null;
  password = '';
  code = '';
  confirming = false;
  sending = false;
  problem = '';

  constructor(private session: SessionService, private http: HttpClient) {}

  ngOnInit(): Promise<void> { return this.load(); }

  get closing(): string { return this.preview?.closingCompanies.join(', ') ?? ''; }
  get ready(): boolean { return !!this.password && (!this.preview?.secondStepOn || !!this.code.trim()); }

  async load(): Promise<void> {
    try {
      this.preview = await firstValueFrom(this.http.get<Preview>(`${environment.apiUrl}/auth/account/deletion`));
    } catch (error) {
      this.problem = accountProblem(problemCode(error));
    }
  }

  checkAgain(): Promise<void> {
    this.problem = '';
    return this.load();
  }

  async remove(): Promise<void> {
    if (this.sending) return;
    this.sending = true;
    this.problem = '';
    try {
      await firstValueFrom(this.http.post(`${environment.apiUrl}/auth/account/delete`, { password: this.password, code: this.preview?.secondStepOn ? this.code.trim() : undefined }));
      this.session.deleted();
    } catch (error) {
      this.problem = accountProblem(problemCode(error));
      this.confirming = false;
      this.sending = false;
      // Something may stand in the way since this page was read.
      if ((error as { status?: number }).status === 409) await this.load();
    }
  }
}
