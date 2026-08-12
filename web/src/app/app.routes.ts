import { Routes } from '@angular/router';

import { HomePage } from './core/layout/home.page';

/// Module routes are lazy-loaded here with loadChildren, one line per module,
/// each carrying its capability requirement (docs/04 §1).
export const routes: Routes = [{ path: '', component: HomePage }];
