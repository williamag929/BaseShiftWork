import { Component, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { SessionService } from 'src/app/core/services/session.service';
import { accountProblem, problemCode } from 'src/app/core/utils/account-problem';
import { ownPath } from 'src/app/core/utils/own-path';
import { LzButtonDirective, LzLogoComponent } from 'src/app/shared/ui';
import { SignInCodeComponent } from '../code/code.component';

/** Where to go once signed in: the company first, except for pages about the person. */
export function enter(router: Router, next: string | null): Promise<boolean> {
  return next?.startsWith('/account') ? router.navigateByUrl(next) : router.navigate(['/company-switch'], { queryParams: next ? { next } : {} });
}

@Component({
  selector: 'app-sign-in',
  standalone: true,
  imports: [FormsModule, RouterLink, LzButtonDirective, LzLogoComponent, SignInCodeComponent],
  templateUrl: './sign-in.component.html',
  styleUrls: ['../account-card.css'],
})
export class SignInComponent implements OnInit {
  state: 'loading' | 'offline' | 'password' | 'code' = 'loading';
  email = '';
  password = '';
  remember = false;
  show = false;
  ticket = '';
  problem = '';
  sending = false;
  private next: string | null = null;

  constructor(private session: SessionService, private router: Router, private route: ActivatedRoute) {}

  async ngOnInit(): Promise<void> {
    this.next = ownPath(this.route.snapshot.queryParamMap.get('next'));
    this.state = 'loading';
    const found = await this.session.restore();
    if (found === 'in') await this.done();
    else this.state = found === 'offline' ? 'offline' : 'password';
  }

  async submit(): Promise<void> {
    if (this.sending || !this.email.trim() || !this.password) return;
    this.sending = true;
    this.problem = '';
    try {
      const answer = await this.session.signIn(this.email.trim(), this.password, this.remember);
      this.password = '';
      if ('ticket' in answer) {
        this.ticket = answer.ticket;
        this.state = 'code';
      } else await this.done();
    } catch (error) {
      const code = problemCode(error);
      this.problem = code.startsWith('wrong_') ? $localize`:@@auth.login.wrong:That email or password isn't right.` : accountProblem(code);
    } finally {
      this.sending = false;
    }
  }

  expired(problem: string): void {
    this.state = 'password';
    this.problem = problem;
  }

  async done(): Promise<void> { await enter(this.router, this.next); }
}
