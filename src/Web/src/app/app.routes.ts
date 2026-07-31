import { Routes } from '@angular/router';

import { Capabilities } from './core/auth/capabilities';
import { authGuard, requireCapability } from './core/auth/guards';
import { landingRedirect } from './core/nav/landing';
import { Shell } from './core/shell/shell';

/**
 * Every screen, lazily loaded, behind the capability its endpoints require.
 *
 * `loadComponent` per route rather than one bundle: a technician who only ever
 * opens the service desk and the verification list should not download the SAP
 * log, the discovery fleet and the organization masters to get there.
 *
 * The guards mirror the server (SKILL.md §7). They hide; they do not enforce.
 */
export const routes: Routes = [
  {
    path: 'login',
    loadComponent: () => import('./features/auth/login-page').then((m) => m.LoginPage),
  },
  {
    path: '',
    component: Shell,
    canActivate: [authGuard],
    children: [
      { path: '', pathMatch: 'full', canActivate: [landingRedirect], children: [] },
      {
        path: 'dashboard',
        canActivate: [requireCapability(Capabilities.reportView)],
        loadComponent: () =>
          import('./features/dashboard/dashboard-page').then((m) => m.DashboardPage),
      },
      {
        path: 'my-assets',
        loadComponent: () =>
          import('./features/allocations/my-assets-page').then((m) => m.MyAssetsPage),
      },
      {
        path: 'assets',
        canActivate: [requireCapability(Capabilities.assetView)],
        loadComponent: () => import('./features/assets/asset-list-page').then((m) => m.AssetListPage),
      },
      {
        path: 'allocations',
        canActivate: [requireCapability(Capabilities.allocationApprove)],
        loadComponent: () =>
          import('./features/allocations/allocations-page').then((m) => m.AllocationsPage),
      },
      {
        path: 'service-desk',
        canActivate: [requireCapability(Capabilities.requestView)],
        loadComponent: () =>
          import('./features/service-desk/ticket-list-page').then((m) => m.TicketListPage),
      },
      {
        path: 'movements',
        canActivate: [requireCapability(Capabilities.movementView)],
        loadComponent: () =>
          import('./features/movements/movement-list-page').then((m) => m.MovementListPage),
      },
      {
        path: 'transfers',
        canActivate: [requireCapability(Capabilities.transferView)],
        loadComponent: () =>
          import('./features/transfers/transfer-list-page').then((m) => m.TransferListPage),
      },
      {
        path: 'verification',
        canActivate: [requireCapability(Capabilities.verificationView)],
        loadComponent: () => import('./features/verification/pv-cycle-page').then((m) => m.PvCyclePage),
      },
      {
        path: 'contracts',
        canActivate: [requireCapability(Capabilities.contractManage)],
        loadComponent: () =>
          import('./features/contracts/contract-list-page').then((m) => m.ContractListPage),
      },
      {
        path: 'qr-labels',
        canActivate: [requireCapability(Capabilities.qrLabelPrint)],
        loadComponent: () => import('./features/assets/qr-label-page').then((m) => m.QrLabelPage),
      },
      {
        path: 'acknowledgements',
        canActivate: [requireCapability(Capabilities.acknowledgementManage)],
        loadComponent: () =>
          import('./features/allocations/acknowledgements-page').then((m) => m.AcknowledgementsPage),
      },
      {
        path: 'organization',
        canActivate: [requireCapability(Capabilities.organizationView)],
        loadComponent: () =>
          import('./features/organization/org-master-page').then((m) => m.OrgMasterPage),
      },
      {
        path: 'custom-fields',
        canActivate: [requireCapability(Capabilities.customFieldManage)],
        loadComponent: () =>
          import('./features/custom-fields/custom-fields-page').then((m) => m.CustomFieldsPage),
      },
      {
        path: 'app-access',
        canActivate: [requireCapability(Capabilities.appAccessManage)],
        loadComponent: () =>
          import('./features/app-access/app-access-page').then((m) => m.AppAccessPage),
      },
      {
        path: 'devices',
        canActivate: [requireCapability(Capabilities.deviceView)],
        loadComponent: () =>
          import('./features/devices/device-health-page').then((m) => m.DeviceHealthPage),
      },
      {
        path: 'sap-sync',
        canActivate: [requireCapability(Capabilities.sapManage)],
        loadComponent: () => import('./features/sap/sap-sync-page').then((m) => m.SapSyncPage),
      },
      {
        path: 'reports',
        canActivate: [requireCapability(Capabilities.reportView)],
        loadComponent: () => import('./features/reports/reports-page').then((m) => m.ReportsPage),
      },
      {
        path: 'admin/roles',
        canActivate: [requireCapability(Capabilities.userManage)],
        loadComponent: () => import('./features/admin/role-admin-page').then((m) => m.RoleAdminPage),
      },
      {
        path: 'software',
        canActivate: [requireCapability(Capabilities.deviceView)],
        loadComponent: () =>
          import('./features/devices/software-catalog-page').then((m) => m.SoftwareCatalogPage),
      },
      {
        path: 'admin/users',
        canActivate: [requireCapability(Capabilities.userManage)],
        loadComponent: () => import('./features/admin/user-admin-page').then((m) => m.UserAdminPage),
      },
      {
        path: 'settings',
        canActivate: [requireCapability(Capabilities.settingsManage)],
        loadComponent: () => import('./features/settings/settings-page').then((m) => m.SettingsPage),
      },
      {
        path: 'notifications',
        loadComponent: () =>
          import('./features/notifications/notification-list-page').then(
            (m) => m.NotificationListPage,
          ),
      },
      {
        // Self-service, so no capability: enrolling a second factor is something
        // a signed-in person does for their own account.
        path: 'security/mfa',
        loadComponent: () =>
          import('./features/auth/mfa-enrollment-page').then((m) => m.MfaEnrollmentPage),
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
