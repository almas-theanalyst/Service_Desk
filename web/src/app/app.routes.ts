import { Routes } from '@angular/router';

import { HomePage } from './core/layout/home.page';
import { ShellPage } from './core/layout/shell.page';

/**
 * Everything renders inside the shell. Module routes are lazy-loaded as
 * children with loadChildren, one line per module, each carrying the capability
 * its screens require (docs/04 §1) — e.g.
 *
 *   {
 *     path: 'allocations',
 *     loadChildren: () => import('./modules/allocations/allocations.routes')
 *       .then((m) => m.ALLOCATIONS_ROUTES),
 *   }
 */
export const routes: Routes = [
  {
    path: '',
    component: ShellPage,
    children: [{ path: '', component: HomePage }],
  },
];
