import { Routes } from '@angular/router';

import { HomePage } from './core/layout/home.page';
import { NotBuiltPage } from './core/layout/not-built.page';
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
    children: [
      { path: '', component: HomePage },
      /* Every module route the menu lists, until that module has its own. A
         lazy loadChildren line above this one takes precedence, so modules
         drop out of the placeholder as they land. */
      { path: '**', component: NotBuiltPage },
    ],
  },
];
