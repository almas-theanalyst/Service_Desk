import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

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
} from '../api.contracts';
import type {
  AcknowledgementListItem,
  AllocationDecisionRequest,
  AllocationListItem,
  AppGrantListItem,
  ApplicationListItem,
  AssetDetail,
  AssetEventItem,
  AssetListPage,
  AssetQuery,
  ContractListItem,
  CreateAssetRequest,
  CreateContractRequest,
  CreateCustomFieldRequest,
  CreateRequestRequest,
  CreateTransferRequest,
  CustomFieldDefinition,
  CustomerSite,
  DashboardSummary,
  DepartmentListItem,
  DeviceHealthItem,
  DiscoveredDeviceItem,
  EmployeeListItem,
  GrantAppAccessRequest,
  LocationListItem,
  MfaConfirmRequest,
  MfaEnrollmentResponse,
  MfaVerifyRequest,
  MovementListItem,
  NavBadges,
  NotificationItem,
  PendingApproval,
  PhotoUploadResponse,
  RecordVerificationRequest,
  RecoveryCodesResponse,
  ReportSeries,
  RequestAllocationRequest,
  RequestCategory,
  RequestHistoryEntry,
  RequestListItem,
  SapSyncLogItem,
  SignInRequest,
  SignInResponse,
  SmtpProfile,
  TransferListItem,
  VendorListItem,
  VerificationCycle,
  VerificationRow,
} from '../models';

/**
 * The live implementations — thin, and deliberately so.
 *
 * Nothing here reshapes a response. A client that renames fields or derives a
 * status becomes a second, undocumented copy of the contract that drifts from
 * the API the moment either side changes. Where a screen needs a different
 * shape, the screen computes it; where the API's shape is wrong, the API is
 * where it gets fixed.
 *
 * Paths are relative (`/api/...`) so the dev-server proxy (proxy.conf.json)
 * forwards them to the API on port 1600 and production serves them same-origin.
 * The bearer interceptor keys off exactly that `/api/` prefix.
 */

@Injectable()
export class HttpIdentityApi extends IdentityApi {
  private readonly http = inject(HttpClient);

  override signIn(request: SignInRequest): Observable<SignInResponse> {
    return this.http.post<SignInResponse>('/api/identity/login', request);
  }

  override verifyMfa(request: MfaVerifyRequest): Observable<SignInResponse> {
    return this.http.post<SignInResponse>('/api/identity/mfa/verify', request);
  }

  override enrollMfa(): Observable<MfaEnrollmentResponse> {
    return this.http.post<MfaEnrollmentResponse>('/api/identity/mfa/enroll', {});
  }

  override confirmMfa(request: MfaConfirmRequest): Observable<RecoveryCodesResponse> {
    return this.http.post<RecoveryCodesResponse>('/api/identity/mfa/confirm', request);
  }
}

@Injectable()
export class HttpAssetsApi extends AssetsApi {
  private readonly http = inject(HttpClient);

  override list(query: AssetQuery): Observable<AssetListPage> {
    let params = new HttpParams();

    // Omitted rather than sent empty: `status=` binds to an empty string
    // server-side, which is a filter for assets whose status is blank.
    if (query.status) {
      params = params.set('status', query.status);
    }

    if (query.search) {
      params = params.set('search', query.search);
    }

    params = params.set('skip', query.skip ?? 0).set('take', query.take ?? 50);

    return this.http.get<AssetListPage>('/api/assets', { params });
  }

  override get(assetId: number): Observable<AssetDetail> {
    return this.http.get<AssetDetail>(`/api/assets/${assetId}`);
  }

  override events(assetId: number): Observable<readonly AssetEventItem[]> {
    return this.http.get<readonly AssetEventItem[]>(`/api/assets/${assetId}/events`);
  }

  override create(request: CreateAssetRequest): Observable<void> {
    return this.http.post<void>('/api/assets', request);
  }

  override scrap(assetId: number): Observable<void> {
    return this.http.post<void>(`/api/assets/${assetId}/scrap`, {});
  }
}

@Injectable()
export class HttpCustomFieldsApi extends CustomFieldsApi {
  private readonly http = inject(HttpClient);

  override list(categoryName: string): Observable<readonly CustomFieldDefinition[]> {
    const params = new HttpParams().set('categoryName', categoryName);
    return this.http.get<readonly CustomFieldDefinition[]>('/api/custom-fields', { params });
  }

  override create(request: CreateCustomFieldRequest): Observable<void> {
    return this.http.post<void>('/api/custom-fields', request);
  }

  override retire(fieldId: number): Observable<void> {
    return this.http.post<void>(`/api/custom-fields/${fieldId}/retire`, {});
  }
}

@Injectable()
export class HttpAllocationsApi extends AllocationsApi {
  private readonly http = inject(HttpClient);

  override list(): Observable<readonly AllocationListItem[]> {
    return this.http.get<readonly AllocationListItem[]>('/api/allocations');
  }

  /**
   * No employee id in the path or query, by design: the API reads it from the
   * token. An endpoint that accepts one is `/allocations/anyones`.
   */
  override mine(): Observable<readonly AllocationListItem[]> {
    return this.http.get<readonly AllocationListItem[]>('/api/allocations/mine');
  }

  override pending(): Observable<readonly PendingApproval[]> {
    return this.http.get<readonly PendingApproval[]>('/api/allocations/pending');
  }

  override request(request: RequestAllocationRequest): Observable<void> {
    return this.http.post<void>('/api/allocations/requests', request);
  }

  override approve(approvalId: number, request: AllocationDecisionRequest): Observable<void> {
    return this.http.post<void>(`/api/allocations/requests/${approvalId}/approve`, request);
  }

  override reject(approvalId: number, request: AllocationDecisionRequest): Observable<void> {
    return this.http.post<void>(`/api/allocations/requests/${approvalId}/reject`, request);
  }

  override requestReturn(allocationId: number): Observable<void> {
    return this.http.post<void>(`/api/allocations/${allocationId}/return-request`, {});
  }

  override receiveReturn(allocationId: number): Observable<void> {
    return this.http.post<void>(`/api/allocations/${allocationId}/receive-return`, {});
  }
}

@Injectable()
export class HttpAcknowledgementsApi extends AcknowledgementsApi {
  private readonly http = inject(HttpClient);

  override list(): Observable<readonly AcknowledgementListItem[]> {
    return this.http.get<readonly AcknowledgementListItem[]>('/api/acks');
  }

  override advance(acknowledgementId: number): Observable<void> {
    return this.http.post<void>(`/api/acks/${acknowledgementId}/advance`, {});
  }

  override sites(): Observable<readonly CustomerSite[]> {
    return this.http.get<readonly CustomerSite[]>('/api/customer-sites');
  }

  override mapAsset(siteId: number, assetId: number): Observable<void> {
    return this.http.post<void>('/api/site-mappings', { siteId, assetId });
  }
}

@Injectable()
export class HttpServiceDeskApi extends ServiceDeskApi {
  private readonly http = inject(HttpClient);

  override list(openOnly: boolean): Observable<readonly RequestListItem[]> {
    const params = new HttpParams().set('openOnly', openOnly);
    return this.http.get<readonly RequestListItem[]>('/api/requests', { params });
  }

  override history(requestId: number): Observable<readonly RequestHistoryEntry[]> {
    return this.http.get<readonly RequestHistoryEntry[]>(`/api/requests/${requestId}/history`);
  }

  override create(request: CreateRequestRequest): Observable<string> {
    return this.http.post<string>('/api/requests', request);
  }

  override assignToMe(requestId: number): Observable<void> {
    return this.http.post<void>(`/api/requests/${requestId}/assign`, {});
  }

  override transition(requestId: number, status: string): Observable<void> {
    return this.http.post<void>(`/api/requests/${requestId}/transition`, { status });
  }

  override close(requestId: number): Observable<void> {
    return this.http.post<void>(`/api/requests/${requestId}/close`, {});
  }
}

@Injectable()
export class HttpMovementsApi extends MovementsApi {
  private readonly http = inject(HttpClient);

  override list(): Observable<readonly MovementListItem[]> {
    return this.http.get<readonly MovementListItem[]>('/api/movements');
  }

  override receive(movementId: number): Observable<void> {
    return this.http.post<void>(`/api/movements/${movementId}/receive`, {});
  }
}

@Injectable()
export class HttpTransfersApi extends TransfersApi {
  private readonly http = inject(HttpClient);

  override list(): Observable<readonly TransferListItem[]> {
    return this.http.get<readonly TransferListItem[]>('/api/transfers');
  }

  override create(request: CreateTransferRequest): Observable<void> {
    return this.http.post<void>('/api/transfers', request);
  }

  override approve(transferId: number): Observable<void> {
    return this.http.post<void>(`/api/transfers/${transferId}/approve`, {});
  }

  override reject(transferId: number): Observable<void> {
    return this.http.post<void>(`/api/transfers/${transferId}/reject`, {});
  }

  override complete(transferId: number): Observable<void> {
    return this.http.post<void>(`/api/transfers/${transferId}/complete`, {});
  }
}

@Injectable()
export class HttpVerificationApi extends VerificationApi {
  private readonly http = inject(HttpClient);

  override currentCycle(): Observable<VerificationCycle> {
    return this.http.get<VerificationCycle>('/api/verification/cycle');
  }

  override rows(cycleId: number): Observable<readonly VerificationRow[]> {
    const params = new HttpParams().set('cycleId', cycleId);
    return this.http.get<readonly VerificationRow[]>('/api/verification/assets', { params });
  }

  override record(request: RecordVerificationRequest): Observable<void> {
    return this.http.post<void>('/api/verification', request);
  }

  override uploadPhoto(
    cycleId: number,
    assetId: number,
    photo: File,
  ): Observable<PhotoUploadResponse> {
    const body = new FormData();
    body.append('file', photo, photo.name);

    // Multipart, so no Content-Type header is set by hand: the browser has to
    // append the boundary itself, and a hand-written header omits it and makes
    // the server reject a body that is otherwise correct.
    const params = new HttpParams().set('cycleId', cycleId).set('assetId', assetId);

    return this.http.post<PhotoUploadResponse>('/api/verification/photo', body, { params });
  }
}

@Injectable()
export class HttpContractsApi extends ContractsApi {
  private readonly http = inject(HttpClient);

  override list(): Observable<readonly ContractListItem[]> {
    return this.http.get<readonly ContractListItem[]>('/api/contracts');
  }

  override create(request: CreateContractRequest): Observable<void> {
    return this.http.post<void>('/api/contracts', request);
  }

  /** The API binds a bare `DateOnly` body here, not an object. */
  override renew(contractId: number, newEndDate: string): Observable<void> {
    return this.http.post<void>(`/api/contracts/${contractId}/renew`, JSON.stringify(newEndDate), {
      headers: { 'Content-Type': 'application/json' },
    });
  }
}

@Injectable()
export class HttpOrganizationApi extends OrganizationApi {
  private readonly http = inject(HttpClient);

  override locations(): Observable<readonly LocationListItem[]> {
    return this.http.get<readonly LocationListItem[]>('/api/organization/locations');
  }

  override departments(): Observable<readonly DepartmentListItem[]> {
    return this.http.get<readonly DepartmentListItem[]>('/api/organization/departments');
  }

  override vendors(): Observable<readonly VendorListItem[]> {
    return this.http.get<readonly VendorListItem[]>('/api/organization/vendors');
  }

  override employees(): Observable<readonly EmployeeListItem[]> {
    return this.http.get<readonly EmployeeListItem[]>('/api/organization/employees');
  }

  override addLocation(locationName: string): Observable<void> {
    return this.http.post<void>('/api/organization/locations', { locationName });
  }

  override addDepartment(departmentName: string): Observable<void> {
    return this.http.post<void>('/api/organization/departments', { departmentName });
  }

  override toggleDepartment(departmentId: number): Observable<void> {
    return this.http.post<void>(`/api/organization/departments/${departmentId}/toggle`, {});
  }
}

@Injectable()
export class HttpAppAccessApi extends AppAccessApi {
  private readonly http = inject(HttpClient);

  override grants(): Observable<readonly AppGrantListItem[]> {
    return this.http.get<readonly AppGrantListItem[]>('/api/app-grants');
  }

  override applications(): Observable<readonly ApplicationListItem[]> {
    return this.http.get<readonly ApplicationListItem[]>('/api/applications');
  }

  override grant(request: GrantAppAccessRequest): Observable<void> {
    return this.http.post<void>('/api/app-grants', request);
  }

  override revoke(grantId: number): Observable<void> {
    return this.http.post<void>(`/api/app-grants/${grantId}/revoke`, {});
  }
}

@Injectable()
export class HttpNotificationsApi extends NotificationsApi {
  private readonly http = inject(HttpClient);

  override list(): Observable<readonly NotificationItem[]> {
    return this.http.get<readonly NotificationItem[]>('/api/notifications');
  }

  override markAllRead(): Observable<void> {
    return this.http.post<void>('/api/notifications/mark-read', {});
  }
}

@Injectable()
export class HttpDashboardApi extends DashboardApi {
  private readonly http = inject(HttpClient);

  override summary(): Observable<DashboardSummary> {
    return this.http.get<DashboardSummary>('/api/dashboard/summary');
  }

  /** One call, one row — five separate badge counts would be five round trips. */
  override navBadges(): Observable<NavBadges> {
    return this.http.get<NavBadges>('/api/dashboard/nav-badges');
  }

  override reports(): Observable<readonly ReportSeries[]> {
    return this.http.get<readonly ReportSeries[]>('/api/reports');
  }
}

@Injectable()
export class HttpSapApi extends SapApi {
  private readonly http = inject(HttpClient);

  override logs(): Observable<readonly SapSyncLogItem[]> {
    return this.http.get<readonly SapSyncLogItem[]>('/api/sap/logs');
  }

  override runSync(): Observable<void> {
    return this.http.post<void>('/api/sap/sync', {});
  }

  override retry(logId: number): Observable<void> {
    return this.http.post<void>(`/api/sap/logs/${logId}/retry`, {});
  }
}

@Injectable()
export class HttpDevicesApi extends DevicesApi {
  private readonly http = inject(HttpClient);

  override health(): Observable<readonly DeviceHealthItem[]> {
    return this.http.get<readonly DeviceHealthItem[]>('/api/devices/health');
  }

  override discovered(): Observable<readonly DiscoveredDeviceItem[]> {
    return this.http.get<readonly DiscoveredDeviceItem[]>('/api/devices/discovered');
  }

  override registerDiscovered(deviceId: number): Observable<void> {
    return this.http.post<void>(`/api/devices/discovered/${deviceId}/register`, {});
  }

  override ignoreDiscovered(deviceId: number): Observable<void> {
    return this.http.post<void>(`/api/devices/discovered/${deviceId}/ignore`, {});
  }

  override raiseTicket(deviceId: number): Observable<void> {
    return this.http.post<void>(`/api/devices/${deviceId}/raise-ticket`, {});
  }
}

@Injectable()
export class HttpSettingsApi extends SettingsApi {
  private readonly http = inject(HttpClient);

  override smtpProfiles(): Observable<readonly SmtpProfile[]> {
    return this.http.get<readonly SmtpProfile[]>('/api/email-settings');
  }

  override setDefaultSmtpProfile(profileId: number): Observable<void> {
    return this.http.post<void>(`/api/email-settings/${profileId}/default`, {});
  }

  override sendTestEmail(): Observable<void> {
    return this.http.post<void>('/api/email-settings/test', {});
  }

  override requestCategories(): Observable<readonly RequestCategory[]> {
    return this.http.get<readonly RequestCategory[]>('/api/request-categories');
  }

  override addRequestCategory(categoryName: string): Observable<void> {
    return this.http.post<void>('/api/request-categories', { categoryName });
  }

  override removeRequestCategory(categoryId: number): Observable<void> {
    return this.http.delete<void>(`/api/request-categories/${categoryId}`);
  }
}
