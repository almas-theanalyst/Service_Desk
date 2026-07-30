import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';

import { SessionService } from './session.service';

/**
 * Sign-in and MFA verification. A 401 from these means "those credentials were
 * not recognised" — the answer to the question being asked — not "your session
 * ended", so they must never trigger the sign-out below, or a mistyped password
 * would bounce the user to the login page they are already standing on.
 */
const CREDENTIAL_PATHS = ['/api/identity/login', '/api/identity/mfa/verify'];

/**
 * Attaches the session token to API calls, and ends the session when the server
 * says that token is no longer good.
 *
 * Scoped to same-origin `/api` paths on purpose. An interceptor that attaches
 * the token to every request will eventually attach it to a third-party URL and
 * hand a valid credential to a server that had no business seeing it.
 *
 * The 401 handling lives here because `SessionService.restore` only runs when
 * the app STARTS. A token that expires while the tab stays open has nothing
 * watching it: every request from that moment 401s, each screen renders its own
 * "could not load — check the connection", and the app goes on looking signed
 * in. That is worse than an outage because it misreports one — every screen
 * blames the network for what is an expired credential.
 */
export const bearerTokenInterceptor: HttpInterceptorFn = (request, next) => {
  if (!request.url.startsWith('/api/')) {
    return next(request);
  }

  const session = inject(SessionService);
  const router = inject(Router);
  const token = session.session()?.accessToken;

  if (!token) {
    return next(request);
  }

  return next(request.clone({ setHeaders: { Authorization: `Bearer ${token}` } })).pipe(
    catchError((error: unknown) => {
      const sessionEnded =
        error instanceof HttpErrorResponse &&
        error.status === 401 &&
        !CREDENTIAL_PATHS.some((path) => request.url.startsWith(path));

      if (sessionEnded) {
        // Cleared first: the guard decides by asking whether a session exists,
        // so navigating before clearing would be waved straight back through.
        session.signOut();

        router.navigate(['/login'], { queryParams: { returnUrl: router.url } });
      }

      // Rethrown either way — the caller still has to stop loading and the
      // screen still has to know its request failed. This only makes sure the
      // reason the user is shown is the true one.
      return throwError(() => error);
    }),
  );
};
