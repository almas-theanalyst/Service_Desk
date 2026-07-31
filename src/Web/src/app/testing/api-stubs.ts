import { Provider } from '@angular/core';
import { Observable, of, throwError } from 'rxjs';

import {
  AcknowledgementsApi,
  AllocationsApi,
  AppAccessApi,
  AssetsApi,
  ContractsApi,
  CustomFieldsApi,
  DashboardApi,
  DevicesApi,
  IdentityApi,
  MovementsApi,
  NotificationsApi,
  OrganizationApi,
  ReportsApi,
  SapApi,
  ServiceDeskApi,
  SettingsApi,
  SoftwareCatalogApi,
  TransfersApi,
  VerificationApi,
} from '../core/api/api.contracts';

/**
 * Stand-in API clients for component specs.
 *
 * Real observables over an in-memory dataset, not spies. A spec that asserts
 * "the stub was called" proves the component reached for something; it does not
 * prove the screen rendered the answer, which is the only thing a user sees.
 * These return data so the assertions can be made against the DOM.
 *
 * Every method is overridable per spec, so a test that needs a failure — the
 * 409 on a stale allocation, the conflict on a duplicate name — provides one
 * without the other twenty methods needing to know.
 */
export type Overrides = Record<string, unknown>;

/** An error shaped like the one `HttpClient` surfaces, for failure paths. */
export function apiError(status: number, detail: string): Observable<never> {
  return throwError(() => ({ status, error: { detail, title: detail, status } }));
}

/**
 * Builds a stub class for one abstract client.
 *
 * Anything not overridden answers with an empty list, so a screen under test
 * renders its empty state rather than throwing on an undefined method — the
 * failure mode that makes a spec suite expensive to keep alive.
 */
function stub<T extends abstract new (...args: never[]) => object>(
  token: T,
  defaults: Overrides,
  overrides: Overrides,
): Provider {
  const merged: Overrides = { ...defaults, ...overrides };

  return {
    provide: token,
    useFactory: () => {
      const instance: Record<string, unknown> = {};

      for (const [name, value] of Object.entries(merged)) {
        instance[name] =
          typeof value === 'function' ? value : (): Observable<unknown> => of(value);
      }

      return instance;
    },
  };
}

/** The empty dashboard, so a KPI row renders zeroes rather than blowing up. */
export const EMPTY_DASHBOARD = {
  totalAssets: 0,
  allocatedAssets: 0,
  inStockAssets: 0,
  underRepairAssets: 0,
  scrappedAssets: 0,
  unmappedAssets: 0,
  openRequests: 0,
  pendingApprovals: 0,
  contractsExpiringSoon: 0,
  verifiedThisCycle: 0,
  agentsReportingToday: 0,
  staleAgents: 0,
  unregisteredDevices: 0,
};

export const EMPTY_BADGES = {
  unreadNotifications: 0,
  pendingAllocations: 0,
  openTickets: 0,
  expiringContracts: 0,
  deviceAlerts: 0,
  unregisteredDevices: 0,
  failedSapSyncs: 0,
};

/**
 * Providers for every API client, with per-client overrides.
 *
 * Usage:
 * ```ts
 * provideApiStubs({ assets: { list: () => of(page) } })
 * ```
 */
export function provideApiStubs(overrides: Record<string, Overrides> = {}): Provider[] {
  const at = (key: string): Overrides => overrides[key] ?? {};

  return [
    stub(IdentityApi, {}, at('identity')),
    stub(
      AssetsApi,
      { list: { items: [], totalCount: 0 }, categories: [], statuses: [], qrLabels: [] },
      at('assets'),
    ),
    stub(CustomFieldsApi, { list: [] }, at('customFields')),
    stub(
      AllocationsApi,
      { list: [], mine: [], overdue: [], pending: [] },
      at('allocations'),
    ),
    stub(AcknowledgementsApi, { list: [], sites: [] }, at('acknowledgements')),
    stub(ServiceDeskApi, { list: [], history: [], categories: [] }, at('serviceDesk')),
    stub(MovementsApi, { list: [] }, at('movements')),
    stub(TransfersApi, { list: [] }, at('transfers')),
    stub(
      VerificationApi,
      { currentCycle: null, cycles: [], rows: [] },
      at('verification'),
    ),
    stub(ContractsApi, { list: [] }, at('contracts')),
    stub(
      OrganizationApi,
      { locations: [], departments: [], vendors: [], employees: [], applications: [] },
      at('organization'),
    ),
    stub(AppAccessApi, { grants: [] }, at('appAccess')),
    stub(NotificationsApi, { list: [], unreadCount: 0 }, at('notifications')),
    stub(
      DashboardApi,
      { summary: EMPTY_DASHBOARD, navBadges: EMPTY_BADGES },
      at('dashboard'),
    ),
    stub(
      ReportsApi,
      {
        ageing: [],
        unmapped: [],
        expiryDue: [],
        pendingVerification: [],
        verificationCompletion: [],
        activeAllocations: [],
        assetValue: [],
        customFieldBreakdown: [],
        idleAssets: [],
        staleAgents: [],
        healthAlerts: [],
        softwareCompliance: [],
      },
      at('reports'),
    ),
    stub(
      SapApi,
      { logs: [], summary: { pendingCount: 0, failedCount: 0, lastSuccessfulOnUtc: null } },
      at('sap'),
    ),
    stub(DevicesApi, { health: [], discovered: [] }, at('devices')),
    stub(SoftwareCatalogApi, { list: [] }, at('softwareCatalog')),
    stub(SettingsApi, { emailProfiles: [] }, at('settings')),
  ];
}
