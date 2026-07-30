import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';

import { SessionService } from '../auth/session.service';

import { NAV_ITEMS } from './nav-items';

/**
 * Where "/" goes, decided by what the caller can actually see.
 *
 * A fixed redirect to `/dashboard` would send an employee — who holds no
 * reporting capability — to a screen the guard immediately bounces them off,
 * and the first thing they would see on signing in is a redirect loop's
 * destination rather than their own assets. So the landing screen is the first
 * nav entry they are permitted, in the order the nav already declares.
 */
export const landingRedirect: CanActivateFn = () => {
  const router = inject(Router);
  const session = inject(SessionService);

  const first = NAV_ITEMS.find(
    (item) => item.capability === null || session.capabilities().includes(item.capability),
  );

  return router.createUrlTree([first?.path ?? '/my-assets']);
};
