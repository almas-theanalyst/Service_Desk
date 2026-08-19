import { Routes } from '@angular/router';

import { capabilityGuard } from '../../core/auth/auth.guard';

export const SERVICE_DESK_ROUTES: Routes = [
  {
    path: 'report-a-service',
    canActivate: [capabilityGuard],
    data: { capabilities: ['request.raise', 'allocation.manage'] },
    loadComponent: () =>
      import('./features/report-a-service/report-a-service.page').then(
        (module) => module.ReportAServicePage,
      ),
  },
  {
    path: 'report-a-service/incident',
    canActivate: [capabilityGuard],
    data: { capabilities: ['request.raise', 'allocation.manage'] },
    loadComponent: () =>
      import('./features/raise-incident/raise-incident.page').then(
        (module) => module.RaiseIncidentPage,
      ),
  },
];
