import { Routes } from '@angular/router';

import { capabilityGuard } from '../../core/auth/auth.guard';

export const SERVICE_LEVEL_ROUTES: Routes = [
  {
    path: '',
    canActivate: [capabilityGuard],
    data: { capabilities: ['calendar.manage', 'organization.view'] },
    loadComponent: () =>
      import('./features/operational-hours/operational-hours.page').then(
        (module) => module.OperationalHoursPage,
      ),
  },
];

export const HOLIDAY_ROUTES: Routes = [
  {
    path: '',
    canActivate: [capabilityGuard],
    data: { capabilities: ['holiday.manage', 'organization.view'] },
    loadComponent: () =>
      import('./features/holidays/holidays.page').then((module) => module.HolidaysPage),
  },
];
