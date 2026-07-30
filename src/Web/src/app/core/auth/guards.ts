import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';

import { SessionService } from './session.service';

/**
 * Signed in, or back to the login page carrying where they were headed.
 */
export const authGuard: CanActivateFn = (_route, state) => {
  const router = inject(Router);
  const session = inject(SessionService);

  return (
    session.isSignedIn() ||
    router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } })
  );
};

/**
 * Keeps a route out of reach without the capability behind it.
 *
 * Cosmetic, like every access check that runs in a browser: the capability list
 * came from the token but lives in storage the user can edit, so this only
 * decides what is *offered*. The API re-checks every request against the signed
 * token, and that is the check that counts (SKILL.md §7).
 *
 * Worth having anyway — routing someone to a screen whose every call returns 403
 * reads as a broken application rather than as a permission they do not hold.
 */
export function requireCapability(...capabilities: readonly string[]): CanActivateFn {
  return () => {
    const router = inject(Router);
    const session = inject(SessionService);

    if (!session.isSignedIn()) {
      return router.createUrlTree(['/login']);
    }

    return session.hasAny(capabilities) ? true : router.createUrlTree(['/my-assets']);
  };
}
