import { Routes } from '@angular/router';

import { anonymousOnlyGuard, authGuard } from './core/auth/auth.guard';
import { HomePage } from './core/layout/home.page';
import { NotBuiltPage } from './core/layout/not-built.page';
import { ShellPage } from './core/layout/shell.page';
import { SignInPage } from './modules/identity/features/sign-in/sign-in.page';

/**
 * Sign-in sits OUTSIDE the shell: there is no navigation to show somebody who
 * has not signed in.
 *
 * Everything else renders inside it and requires a session. Module routes are
 * lazy-loaded as children with loadChildren, one line per module, each carrying
 * the capability its screens require (docs/04 §1) — e.g.
 *
 *   {
 *     path: 'allocations',
 *     loadChildren: () => import('./modules/allocations/allocations.routes')
 *       .then((m) => m.ALLOCATIONS_ROUTES),
 *   }
 */
export const routes: Routes = [
  {
    path: 'login',
    component: SignInPage,
    canActivate: [anonymousOnlyGuard],
  },
  {
    path: '',
    component: ShellPage,
    canActivate: [authGuard],
    children: [
      { path: '', component: HomePage },
      {
        path: 'service-desk',
        loadChildren: () =>
          import('./modules/service-desk/service-desk.routes').then(
            (module) => module.SERVICE_DESK_ROUTES,
          ),
      },
      {
        path: 'operation-hours',
        loadChildren: () =>
          import('./modules/service-level/service-level.routes').then(
            (module) => module.SERVICE_LEVEL_ROUTES,
          ),
      },
      {
        path: 'holidays',
        loadChildren: () =>
          import('./modules/service-level/service-level.routes').then(
            (module) => module.HOLIDAY_ROUTES,
          ),
      },
      /* Every module route the menu lists, until that module has its own. A
         lazy loadChildren line above this one takes precedence, so modules
         drop out of the placeholder as they land. */
      { path: '**', component: NotBuiltPage },
    ],
  },
];
