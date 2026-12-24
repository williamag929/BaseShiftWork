import { HttpErrorResponse } from '@angular/common/http';

/** The code of the API, or what the status alone says. */
export function problemCode(error: unknown): string {
  const { status, error: body } = (error ?? {}) as HttpErrorResponse;
  return body?.code ?? (status === 401 ? 'wrong_password' : status === 429 ? 'locked' : status === 0 || status >= 500 || !status ? 'offline' : 'unknown');
}

/** What went wrong with an account request, in words the person can act on. */
export function accountProblem(code: string): string {
  switch (code) {
    case 'too_short': return $localize`:@@auth.account_link.too_short:Use 10 characters or more.`;
    case 'too_common': return $localize`:@@auth.account_link.too_common:Many people use that password. Choose another one.`;
    case 'same_as_email': return $localize`:@@auth.account_link.same_as_email:Your password can't be your email.`;
    case 'mismatch': return $localize`:@@auth.account_link.mismatch:The two passwords are different.`;
    case 'company_email_taken': return $localize`:@@auth.account_link.company_email_taken:Another company already uses that company email. Sign up again with a different one.`;
    case 'already_in_company': return $localize`:@@auth.account_link.already_in_company:You already belong to this company with another employee record. Ask your manager to check it.`;
    case 'wrong_sign_in':
    case 'wrong_password': return $localize`:@@auth.account_link.wrong_password:That isn't your Loqzen password.`;
    case 'wrong_code': return $localize`:@@account.problem.wrong_code:That code isn't right. Use the newest one.`;
    case 'ticket_expired': return $localize`:@@account.problem.ticket_expired:That took too long. Enter your password again.`;
    case 'email_not_verified': return $localize`:@@account.problem.email_not_verified:Confirm your email first.`;
    case 'other_address': return $localize`:@@account.problem.other_address:Loqzen has another address. Open the one in our emails and sign in there.`;
    case 'locked': return $localize`:@@auth.account_link.locked:Too many tries. Wait a few minutes and try again.`;
    case 'code_required': return $localize`:@@account.problem.code_required:Type the verification code.`;
    case 'clocked_in': return $localize`:@@account.problem.clocked_in:You are clocked in. Clock out first.`;
    case 'only_admin': return $localize`:@@account.problem.only_admin:Make somebody else an administrator first.`;
    case 'subscription_not_cancelled': return $localize`:@@account.problem.subscription_not_cancelled:The subscription could not be cancelled, so nothing was deleted. Try again in a few minutes.`;
    case 'offline': return $localize`:@@auth.account_link.offline:We couldn't reach Loqzen. Check your connection and try again.`;
    default: return $localize`:@@account.problem.unknown:Something went wrong. Try again.`;
  }
}

/** Before asking the server, which checks again. */
export const passwordProblem = (password: string, repeated: string): string =>
  password.length < 10 ? accountProblem('too_short') : password !== repeated ? accountProblem('mismatch') : '';
