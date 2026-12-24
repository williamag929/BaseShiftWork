import { HttpErrorResponse } from '@angular/common/http';

export class LastAdminError extends Error {
  static from(err: HttpErrorResponse): LastAdminError | null {
    if (err?.status !== 409 || err.error?.code !== 'last_admin') return null;
    return new LastAdminError($localize`:@@account.problem.last_admin:This is the only administrator who can sign in. Give somebody else the Admin role first.`);
  }
}
