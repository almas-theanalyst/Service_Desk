import { Provider, Type } from '@angular/core';

import { environment } from '../../../environments/environment';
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
  SapApi,
  ServiceDeskApi,
  SettingsApi,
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
  HttpSapApi,
  HttpServiceDeskApi,
  HttpSettingsApi,
  HttpTransfersApi,
  HttpVerificationApi,
} from './http/http-clients';
import {
  MockAcknowledgementsApi,
  MockAllocationsApi,
  MockAppAccessApi,
  MockAssetsApi,
  MockContractsApi,
  MockCustomFieldsApi,
  MockDashboardApi,
  MockDevicesApi,
  MockIdentityApi,
  MockMovementsApi,
  MockNotificationsApi,
  MockOrganizationApi,
  MockSapApi,
  MockServiceDeskApi,
  MockSettingsApi,
  MockTransfersApi,
  MockVerificationApi,
} from './mock/mock-clients';

/**
 * The whole mock/live cutover, in one table.
 *
 * Every row is one abstract client and its two implementations. Flipping
 * `environment.useMockApi` swaps all of them at once — there is deliberately no
 * per-feature switch, because a half-mocked app shows a dashboard built from
 * seed data beside a grid built from the API and nobody can tell which numbers
 * are real.
 */
const BINDINGS: readonly [abstract new (...args: never[]) => unknown, Type<unknown>, Type<unknown>][] = [
  [IdentityApi, HttpIdentityApi, MockIdentityApi],
  [AssetsApi, HttpAssetsApi, MockAssetsApi],
  [CustomFieldsApi, HttpCustomFieldsApi, MockCustomFieldsApi],
  [AllocationsApi, HttpAllocationsApi, MockAllocationsApi],
  [AcknowledgementsApi, HttpAcknowledgementsApi, MockAcknowledgementsApi],
  [ServiceDeskApi, HttpServiceDeskApi, MockServiceDeskApi],
  [MovementsApi, HttpMovementsApi, MockMovementsApi],
  [TransfersApi, HttpTransfersApi, MockTransfersApi],
  [VerificationApi, HttpVerificationApi, MockVerificationApi],
  [ContractsApi, HttpContractsApi, MockContractsApi],
  [OrganizationApi, HttpOrganizationApi, MockOrganizationApi],
  [AppAccessApi, HttpAppAccessApi, MockAppAccessApi],
  [NotificationsApi, HttpNotificationsApi, MockNotificationsApi],
  [DashboardApi, HttpDashboardApi, MockDashboardApi],
  [SapApi, HttpSapApi, MockSapApi],
  [DevicesApi, HttpDevicesApi, MockDevicesApi],
  [SettingsApi, HttpSettingsApi, MockSettingsApi],
];

export function provideAmsApi(): Provider[] {
  return BINDINGS.map(([token, live, mock]) => ({
    provide: token,
    useClass: environment.useMockApi ? mock : live,
  }));
}
