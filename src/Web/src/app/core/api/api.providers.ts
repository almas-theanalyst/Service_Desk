import { Provider, Type } from '@angular/core';

import {
  AcknowledgementsApi,
  AllocationsApi,
  AppAccessApi,
  AssetsApi,
  ContractsApi,
  CustomFieldsApi,
  DashboardApi,
  DevicesApi,
  IdentityAdminApi,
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
} from './api.contracts';
import {
  HttpAcknowledgementsApi,
  HttpAllocationsApi,
  HttpAppAccessApi,
  HttpAssetsApi,
  HttpContractsApi,
  HttpCustomFieldsApi,
  HttpDashboardApi,
  HttpDevicesApi,
  HttpIdentityAdminApi,
  HttpIdentityApi,
  HttpMovementsApi,
  HttpNotificationsApi,
  HttpOrganizationApi,
  HttpReportsApi,
  HttpSapApi,
  HttpServiceDeskApi,
  HttpSettingsApi,
  HttpSoftwareCatalogApi,
  HttpTransfersApi,
  HttpVerificationApi,
} from './http/http-clients';

/**
 * Each abstract client bound to its implementation.
 *
 * One implementation each. Screens depend on the abstract class rather than the
 * concrete one, which is what lets a spec provide a stub for any of these
 * tokens without the app knowing.
 */
const BINDINGS: readonly [abstract new (...args: never[]) => unknown, Type<unknown>][] = [
  [IdentityApi, HttpIdentityApi],
  [IdentityAdminApi, HttpIdentityAdminApi],
  [AssetsApi, HttpAssetsApi],
  [CustomFieldsApi, HttpCustomFieldsApi],
  [AllocationsApi, HttpAllocationsApi],
  [AcknowledgementsApi, HttpAcknowledgementsApi],
  [ServiceDeskApi, HttpServiceDeskApi],
  [MovementsApi, HttpMovementsApi],
  [TransfersApi, HttpTransfersApi],
  [VerificationApi, HttpVerificationApi],
  [ContractsApi, HttpContractsApi],
  [OrganizationApi, HttpOrganizationApi],
  [AppAccessApi, HttpAppAccessApi],
  [NotificationsApi, HttpNotificationsApi],
  [DashboardApi, HttpDashboardApi],
  [ReportsApi, HttpReportsApi],
  [SapApi, HttpSapApi],
  [DevicesApi, HttpDevicesApi],
  [SoftwareCatalogApi, HttpSoftwareCatalogApi],
  [SettingsApi, HttpSettingsApi],
];

export function provideAmsApi(): Provider[] {
  return BINDINGS.map(([token, implementation]) => ({
    provide: token,
    useClass: implementation,
  }));
}
