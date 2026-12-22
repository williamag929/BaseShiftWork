import { HttpErrorResponse, HttpEvent, HttpHandler, HttpInterceptor, HttpRequest } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Observable, from, throwError } from 'rxjs';
import { catchError, switchMap } from 'rxjs/operators';
import { environment } from 'src/environments/environment';
import { SessionService } from '../services/session.service';

/** Before signing in there is no token to send, and asking for one would only delay them. */
const PUBLIC = /^\/auth\/(sign-up|sign-in|renew|accept-invite|email\/|password\/(forgot|reset)|invitations\/)/;

/** Signs what goes to our API, and nothing else. */
@Injectable()
export class AuthInterceptor implements HttpInterceptor {
  constructor(private session: SessionService) {}

  intercept(request: HttpRequest<unknown>, next: HttpHandler): Observable<HttpEvent<unknown>> {
    const api = environment.apiUrl;
    if (!request.url.startsWith(`${api}/`) || PUBLIC.test(request.url.slice(api.length))) return next.handle(request);

    const send = (token: string | null) => next.handle(token ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : request);
    return from(this.session.token()).pipe(
      switchMap((token) => send(token).pipe(
        catchError((error: HttpErrorResponse) => {
          if (error.status === 403 && error.error?.code === 'second_step_required') this.session.askSecondStep();
          if (error.status !== 401 || !token) return throwError(() => error);
          return from(this.session.renew()).pipe(
            switchMap((result) => result === 'renewed' ? from(this.session.token()).pipe(switchMap(send)) : throwError(() => error)),
          );
        }),
      )),
    );
  }
}
