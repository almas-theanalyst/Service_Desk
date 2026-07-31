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
 * There used to be two implementations of every row here and a build flag
 * choosing between them, because the API could not yet serve a list. It can
 * now, and the second set has been deleted rather than left to rot: a mock that
 * agrees with a hand-written model instead of with the server is how this app
 * ended up calling twenty-five routes that had never existed.
 *
 * Screens still depend on the abstract class rather than the implementation, so
 * a spec can provide a stub for any one of these tokens.
 */
const BINDINGS: readonly [abstract new (...args: never[]) => unknown, Type<unknown>][] = [
  [IdentityApi, HttpIdentityApi],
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
