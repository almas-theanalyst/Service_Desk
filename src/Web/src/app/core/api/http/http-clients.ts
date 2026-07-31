import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, forkJoin, map } from 'rxjs';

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
} from '../api.contracts';
import type {
  AcknowledgementRow,
  AssetCategoryRow,
  AssetStatusRow,
  CapabilityDetail,
  CreateRoleRequest,
  CreateUserRequest,
  CreatedEmployee,
  CreatedLookup,
  CreatedMovement,
  ActiveAllocation,
  AgeingBand,
  AllocationDecisionRequest,
  AllocationListItem,
  AssetDetail,
  AssetListPage,
  AssetQuery,
  AssetValueRow,
  ContractDetail,
  ContractListItem,
  CreateAssetRequest,
  CreateContractRequest,
  CreateCycleRequest,
  CreateMovementRequest,
  CreateRequestRequest,
  CreateTransferRequest,
  CustomFieldBreakdown,
  CustomFieldDetail,
  CycleProgress,
  CycleRow,
  DashboardSummary,
  DepartmentListItem,
  DeviceRow,
  DiscoveredDeviceRow,
  EmailProfileRow,
  EmployeeListItem,
  ExpiryDue,
  GrantAccessRequest,
  ApplicationRow,
  GrantRow,
  HealthAlertRow,
  IdleAsset,
  IssuedKeyResponse,
  LocationListItem,
  MfaConfirmRequest,
  MfaEnrollmentResponse,
  MfaVerifyRequest,
  MovementListItem,
  NavBadges,
  NotificationItem,
  PendingApproval,
  PendingVerification,
  PhotoUploadResponse,
  QrAssignment,
  QrLabel,
  RecordVerificationRequest,
  RecoveryCodesResponse,
  RegisterDeviceRequest,
  RequestAllocationRequest,
  RequestCategoryRow,
  RequestHistoryEntry,
  RequestListItem,
  RequestTransition,
  RoleDetail,
  SaveCustomFieldRequest,
  SaveEmailProfileRequest,
  SaveEmployeeRequest,
  SaveLocationRequest,
  SaveSiteRequest,
  SaveVendorRequest,
  SetBranchesRequest,
  SetOverrideRequest,
  SignInRequest,
  SignInResponse,
  SiteRow,
  SoftwareCatalogRequest,
  SoftwareCatalogRow,
  SoftwareComplianceRow,
  StaleAgent,
  SyncLogRow,
  SyncSummary,
  TransferListItem,
  UnmappedAsset,
  UpdateAssetRequest,
  UpdateContractRequest,
  UserRow,
  VendorListItem,
  VerificationCompletion,
  VerificationRow,
} from '../models';
import { TypedHttp } from './typed-http';

/**
 * The API clients — thin, and deliberately so.
 *
 * Nothing here reshapes a response. A client that renames fields or derives a
 * status becomes a second, undocumented copy of the contract that drifts from
 * the API the moment either side changes. Where a screen needs a different
 * shape, the screen computes it; where the API's shape is wrong, the API is
 * where it gets fixed.
 *
 * Every call goes through {@link TypedHttp}, so the route, its path parameters
 * and the request body are checked against the generated OpenAPI types when the
 * app compiles rather than when somebody opens the screen.
 *
 * Paths are relative (`/api/...`) so the dev-server proxy (proxy.conf.json)
 * forwards them to the API on port 1600 and production serves them same-origin.
 * The bearer interceptor keys off exactly that `/api/` prefix.
 */

@Injectable()
export class HttpIdentityApi extends IdentityApi {
  private readonly api = inject(TypedHttp);

  signIn(request: SignInRequest): Observable<SignInResponse> {
    return this.api.post('/api/identity/login', request);
  }

  verifyMfa(request: MfaVerifyRequest): Observable<SignInResponse> {
    return this.api.post('/api/identity/mfa/verify', request);
  }

  enrollMfa(): Observable<MfaEnrollmentResponse> {
    return this.api.post('/api/identity/mfa/enroll', undefined as never);
  }

  confirmMfa(request: MfaConfirmRequest): Observable<RecoveryCodesResponse> {
    return this.api.post('/api/identity/mfa/confirm', request);
  }

  disableMfa(): Observable<void> {
    return this.api.delete('/api/identity/mfa');
  }

  regenerateRecoveryCodes(): Observable<RecoveryCodesResponse> {
    return this.api.post('/api/identity/mfa/recovery-codes', undefined as never);
  }

  changePassword(currentPassword: string, newPassword: string): Observable<void> {
    return this.api.post('/api/identity/change-password', { currentPassword, newPassword });
  }
}

@Injectable()
export class HttpIdentityAdminApi extends IdentityAdminApi {
  private readonly api = inject(TypedHttp);

  users(): Observable<readonly UserRow[]> {
    return this.api.get('/api/identity/users');
  }

  createUser(request: CreateUserRequest): Observable<UserRow> {
    return this.api.post('/api/identity/users', request);
  }

  lock(userId: number): Observable<void> {
    return this.api.post('/api/identity/users/{userId}/lock', undefined as never, {
      path: { userId },
    });
  }

  unlock(userId: number): Observable<void> {
    return this.api.post('/api/identity/users/{userId}/unlock', undefined as never, {
      path: { userId },
    });
  }

  resetPassword(userId: number, temporaryPassword: string): Observable<void> {
    return this.api.post(
      '/api/identity/users/{userId}/reset-password',
      { temporaryPassword },
      { path: { userId } },
    );
  }

  addRole(userId: number, roleId: number): Observable<void> {
    return this.api.post('/api/identity/users/{userId}/roles', { roleId }, { path: { userId } });
  }

  removeRole(userId: number, roleId: number): Observable<void> {
    return this.api.delete('/api/identity/users/{userId}/roles/{roleId}', {
      path: { userId, roleId },
    });
  }

  setBranches(userId: number, request: SetBranchesRequest): Observable<void> {
    return this.api.put('/api/identity/users/{userId}/branches', request, { path: { userId } });
  }

  setOverride(userId: number, request: SetOverrideRequest): Observable<void> {
    return this.api.put('/api/identity/users/{userId}/overrides', request, { path: { userId } });
  }

  clearOverride(userId: number, capability: string): Observable<void> {
    return this.api.delete('/api/identity/users/{userId}/overrides/{capability}', {
      path: { userId, capability },
    });
  }

  roles(): Observable<readonly RoleDetail[]> {
    return this.api.get('/api/identity/roles');
  }

  createRole(request: CreateRoleRequest): Observable<RoleDetail> {
    return this.api.post('/api/identity/roles', request);
  }

  grantRoleCapability(roleId: number, capability: string): Observable<void> {
    return this.api.post(
      '/api/identity/roles/{roleId}/capabilities',
      { capability },
      { path: { roleId } },
    );
  }

  revokeRoleCapability(roleId: number, capability: string): Observable<void> {
    return this.api.delete('/api/identity/roles/{roleId}/capabilities/{capability}', {
      path: { roleId, capability },
    });
  }

  capabilities(): Observable<readonly CapabilityDetail[]> {
    return this.api.get('/api/identity/capabilities');
  }
}

@Injectable()
export class HttpAssetsApi extends AssetsApi {
  private readonly api = inject(TypedHttp);

  list(query: AssetQuery): Observable<AssetListPage> {
    return this.api.get('/api/assets', { query });
  }

  get(assetId: number): Observable<AssetDetail> {
    return this.api.get('/api/assets/{assetId}', { path: { assetId } });
  }

  byQr(qrValue: string): Observable<AssetDetail> {
    return this.api.get('/api/assets/by-qr/{qrValue}', { path: { qrValue } });
  }

  create(request: CreateAssetRequest): Observable<unknown> {
    return this.api.post('/api/assets', request);
  }

  update(assetId: number, request: UpdateAssetRequest): Observable<void> {
    return this.api.put('/api/assets/{assetId}', request, { path: { assetId } });
  }

  scrap(assetId: number, reason: string): Observable<void> {
    return this.api.post('/api/assets/{assetId}/scrap', { reason }, { path: { assetId } });
  }

  customValues(assetId: number): Observable<Record<string, string>> {
    return this.api.get('/api/assets/{assetId}/custom-values', { path: { assetId } });
  }

  setCustomValues(assetId: number, values: Record<string, string>): Observable<void> {
    return this.api.put('/api/assets/{assetId}/custom-values', { values }, { path: { assetId } });
  }

  assignQr(assetId: number): Observable<QrAssignment> {
    return this.api.post('/api/assets/{assetId}/qr', undefined as never, { path: { assetId } });
  }

  qrLabels(): Observable<readonly QrLabel[]> {
    return this.api.get('/api/assets/qr-labels');
  }

  qrLabelSheet(sheet: string, take: number): Observable<Blob> {
    return this.api.getBlob('/api/assets/qr-labels/sheet', { query: { sheet, take } });
  }

  categories(): Observable<readonly AssetCategoryRow[]> {
    return this.api.get('/api/assets/categories');
  }

  statuses(): Observable<readonly AssetStatusRow[]> {
    return this.api.get('/api/assets/statuses');
  }
}

@Injectable()
export class HttpCustomFieldsApi extends CustomFieldsApi {
  private readonly api = inject(TypedHttp);

  list(): Observable<readonly CustomFieldDetail[]> {
    return this.api.get('/api/assets/custom-fields');
  }

  create(request: SaveCustomFieldRequest): Observable<CustomFieldDetail> {
    return this.api.post('/api/assets/custom-fields', request);
  }

  retire(definitionId: number): Observable<void> {
    return this.api.post('/api/assets/custom-fields/{definitionId}/retire', undefined as never, {
      path: { definitionId },
    });
  }

  addOption(definitionId: number, optionValue: string, displayOrder: number): Observable<void> {
    return this.api.post(
      '/api/assets/custom-fields/{definitionId}/options',
      { optionValue, displayOrder },
      { path: { definitionId } },
    );
  }
}

@Injectable()
export class HttpAllocationsApi extends AllocationsApi {
  private readonly api = inject(TypedHttp);

  list(): Observable<readonly AllocationListItem[]> {
    return this.api.get('/api/allocations');
  }

  mine(): Observable<readonly AllocationListItem[]> {
    return this.api.get('/api/allocations/mine');
  }

  overdue(): Observable<readonly AllocationListItem[]> {
    return this.api.get('/api/allocations/overdue');
  }

  pending(): Observable<readonly PendingApproval[]> {
    return this.api.get('/api/allocations/pending');
  }

  request(request: RequestAllocationRequest): Observable<unknown> {
    return this.api.post('/api/allocations/requests', request);
  }

  approve(approvalId: number): Observable<void> {
    return this.api.post('/api/allocations/requests/{approvalId}/approve', undefined as never, {
      path: { approvalId },
    });
  }

  reject(approvalId: number, request: AllocationDecisionRequest): Observable<void> {
    return this.api.post('/api/allocations/requests/{approvalId}/reject', request, {
      path: { approvalId },
    });
  }

  requestReturn(allocationId: number): Observable<void> {
    return this.api.post('/api/allocations/{allocationId}/return-request', undefined as never, {
      path: { allocationId },
    });
  }

  receiveReturn(allocationId: number): Observable<void> {
    return this.api.post('/api/allocations/{allocationId}/receive-return', undefined as never, {
      path: { allocationId },
    });
  }
}

@Injectable()
export class HttpAcknowledgementsApi extends AcknowledgementsApi {
  private readonly api = inject(TypedHttp);

  list(): Observable<readonly AcknowledgementRow[]> {
    return this.api.get('/api/allocations/acknowledgements');
  }

  generate(allocationId: number): Observable<unknown> {
    return this.api.post('/api/allocations/{allocationId}/acknowledgement', undefined as never, {
      path: { allocationId },
    });
  }

  sign(allocationId: number, signatureImagePath: string): Observable<void> {
    return this.api.post(
      '/api/allocations/{allocationId}/acknowledgement/sign',
      { signatureImagePath },
      { path: { allocationId } },
    );
  }

  approve(allocationId: number): Observable<void> {
    return this.api.post(
      '/api/allocations/{allocationId}/acknowledgement/approve',
      undefined as never,
      { path: { allocationId } },
    );
  }

  sites(): Observable<readonly SiteRow[]> {
    return this.api.get('/api/allocations/customer-sites');
  }

  createSite(request: SaveSiteRequest): Observable<SiteRow> {
    return this.api.post('/api/allocations/customer-sites', request);
  }

  mapAsset(siteId: number, assetId: number): Observable<unknown> {
    return this.api.post('/api/allocations/site-mappings', { customerSiteId: siteId, assetId });
  }

  removeMapping(mappingId: number): Observable<void> {
    return this.api.post('/api/allocations/site-mappings/{mappingId}/remove', undefined as never, {
      path: { mappingId },
    });
  }
}

@Injectable()
export class HttpServiceDeskApi extends ServiceDeskApi {
  private readonly api = inject(TypedHttp);

  list(openOnly: boolean): Observable<readonly RequestListItem[]> {
    return this.api.get('/api/requests', { query: { openOnly } });
  }

  history(requestId: number): Observable<readonly RequestHistoryEntry[]> {
    return this.api.get('/api/requests/{requestId}/history', { path: { requestId } });
  }

  categories(): Observable<readonly RequestCategoryRow[]> {
    return this.api.get('/api/requests/categories');
  }

  create(request: CreateRequestRequest): Observable<string> {
    return this.api.post('/api/requests', request);
  }

  /**
   * Assigns a ticket.
   *
   * The server takes a required user id: unassigning is not this endpoint's
   * job, and passing null here would have posted `assignedToUserId: null` for a
   * field the contract says is always present.
   */
  assign(requestId: number, userId: number): Observable<void> {
    return this.api.post(
      '/api/requests/{requestId}/assign',
      { assignedToUserId: userId },
      { path: { requestId } },
    );
  }

  /**
   * Dispatches to the move's own endpoint.
   *
   * The switch is exhaustive over `RequestTransition`, so adding a move to the
   * union without adding it here is a compile error rather than a call that
   * silently does nothing.
   */
  transition(requestId: number, move: RequestTransition, notes: string | null): Observable<void> {
    const body = { notes };
    const path = { requestId };

    switch (move) {
      case 'start':
        return this.api.post('/api/requests/{requestId}/start', body, { path });
      case 'hold':
        return this.api.post('/api/requests/{requestId}/hold', body, { path });
      case 'resolve':
        return this.api.post('/api/requests/{requestId}/resolve', body, { path });
      case 'close':
        return this.api.post('/api/requests/{requestId}/close', body, { path });
      case 'reject':
        return this.api.post('/api/requests/{requestId}/reject', body, { path });
      case 'reopen':
        return this.api.post('/api/requests/{requestId}/reopen', body, { path });
    }
  }
}

@Injectable()
export class HttpMovementsApi extends MovementsApi {
  private readonly api = inject(TypedHttp);

  list(): Observable<readonly MovementListItem[]> {
    return this.api.get('/api/movements');
  }

  create(request: CreateMovementRequest): Observable<CreatedMovement> {
    return this.api.post('/api/movements', request);
  }

  receive(movementId: number): Observable<void> {
    return this.api.post('/api/movements/{movementId}/receive', undefined as never, {
      path: { movementId },
    });
  }
}

@Injectable()
export class HttpTransfersApi extends TransfersApi {
  private readonly api = inject(TypedHttp);

  list(): Observable<readonly TransferListItem[]> {
    return this.api.get('/api/transfers');
  }

  create(request: CreateTransferRequest): Observable<unknown> {
    return this.api.post('/api/transfers', request);
  }

  approve(transferId: number): Observable<void> {
    return this.api.post('/api/transfers/{transferId}/approve', undefined as never, {
      path: { transferId },
    });
  }

  reject(transferId: number, reason: string): Observable<void> {
    return this.api.post(
      '/api/transfers/{transferId}/reject',
      { remarks: reason },
      { path: { transferId } },
    );
  }

  complete(transferId: number): Observable<void> {
    return this.api.post('/api/transfers/{transferId}/complete', undefined as never, {
      path: { transferId },
    });
  }

  cancel(transferId: number): Observable<void> {
    return this.api.post('/api/transfers/{transferId}/cancel', undefined as never, {
      path: { transferId },
    });
  }
}

@Injectable()
export class HttpVerificationApi extends VerificationApi {
  private readonly api = inject(TypedHttp);
  private readonly http = inject(HttpClient);

  currentCycle(): Observable<CycleProgress> {
    return this.api.get('/api/verification/cycle');
  }

  cycles(): Observable<readonly CycleRow[]> {
    return this.api.get('/api/verification/cycles');
  }

  createCycle(request: CreateCycleRequest): Observable<CycleRow> {
    return this.api.post('/api/verification/cycles', request);
  }

  closeCycle(cycleId: number): Observable<void> {
    return this.api.post('/api/verification/cycles/{cycleId}/close', undefined as never, {
      path: { cycleId },
    });
  }

  rows(): Observable<readonly VerificationRow[]> {
    return this.api.get('/api/verification/assets');
  }

  record(request: RecordVerificationRequest): Observable<unknown> {
    return this.api.post('/api/verification', request);
  }

  /**
   * The one call that does not go through {@link TypedHttp}.
   *
   * It posts multipart rather than JSON, which the generated request types do
   * not describe. Routed through `HttpClient` directly rather than widening the
   * typed layer to accept bodies it cannot check.
   */
  uploadPhoto(photo: File): Observable<PhotoUploadResponse> {
    const form = new FormData();
    form.append('photo', photo, photo.name);

    return this.http.post<PhotoUploadResponse>('/api/verification/photo', form);
  }
}

@Injectable()
export class HttpContractsApi extends ContractsApi {
  private readonly api = inject(TypedHttp);

  list(): Observable<readonly ContractListItem[]> {
    return this.api.get('/api/contracts');
  }

  get(contractId: number): Observable<ContractDetail> {
    return this.api.get('/api/contracts/{contractId}', { path: { contractId } });
  }

  create(request: CreateContractRequest): Observable<unknown> {
    return this.api.post('/api/contracts', request);
  }

  update(contractId: number, request: UpdateContractRequest): Observable<void> {
    return this.api.put('/api/contracts/{contractId}', request, { path: { contractId } });
  }

  delete(contractId: number): Observable<void> {
    return this.api.delete('/api/contracts/{contractId}', { path: { contractId } });
  }

  renew(contractId: number, newEndDate: string): Observable<void> {
    return this.api.post('/api/contracts/{contractId}/renew', newEndDate, { path: { contractId } });
  }

  linkAssets(contractId: number, assetIds: readonly number[]): Observable<void> {
    return this.api.post(
      '/api/contracts/{contractId}/assets',
      { assetIds: [...assetIds] },
      { path: { contractId } },
    );
  }

  unlinkAsset(contractId: number, assetId: number): Observable<void> {
    return this.api.delete('/api/contracts/{contractId}/assets/{assetId}', {
      path: { contractId, assetId },
    });
  }
}

@Injectable()
export class HttpOrganizationApi extends OrganizationApi {
  private readonly api = inject(TypedHttp);

  locations(): Observable<readonly LocationListItem[]> {
    return this.api.get('/api/organization/locations');
  }

  departments(): Observable<readonly DepartmentListItem[]> {
    return this.api.get('/api/organization/departments');
  }

  vendors(): Observable<readonly VendorListItem[]> {
    return this.api.get('/api/organization/vendors');
  }

  employees(): Observable<readonly EmployeeListItem[]> {
    return this.api.get('/api/organization/employees');
  }

  applications(): Observable<readonly ApplicationRow[]> {
    return this.api.get('/api/organization/applications');
  }

  addLocation(locationCode: string, locationName: string): Observable<unknown> {
    return this.api.post('/api/organization/locations', {
      locationCode,
      locationName,
      isHeadOffice: false,
    });
  }

  addDepartment(departmentName: string): Observable<unknown> {
    return this.api.post('/api/organization/departments', { departmentName });
  }

  toggleDepartment(departmentId: number): Observable<void> {
    return this.api.post('/api/organization/departments/{departmentId}/toggle', undefined as never, {
      path: { departmentId },
    });
  }

  updateLocation(locationId: number, request: SaveLocationRequest): Observable<void> {
    return this.api.put('/api/organization/locations/{locationId}', request, {
      path: { locationId },
    });
  }

  addVendor(request: SaveVendorRequest): Observable<CreatedLookup> {
    return this.api.post('/api/organization/vendors', request);
  }

  updateVendor(vendorId: number, request: SaveVendorRequest): Observable<void> {
    return this.api.put('/api/organization/vendors/{vendorId}', request, { path: { vendorId } });
  }

  addEmployee(request: SaveEmployeeRequest): Observable<CreatedEmployee> {
    return this.api.post('/api/organization/employees', request);
  }

  updateEmployee(employeeId: number, request: SaveEmployeeRequest): Observable<void> {
    return this.api.put('/api/organization/employees/{employeeId}', request, {
      path: { employeeId },
    });
  }

  deactivateEmployee(employeeId: number): Observable<void> {
    return this.api.post(
      '/api/organization/employees/{employeeId}/deactivate',
      undefined as never,
      { path: { employeeId } },
    );
  }

  addApplication(applicationName: string): Observable<CreatedLookup> {
    return this.api.post('/api/organization/applications', { applicationName });
  }
}

@Injectable()
export class HttpAppAccessApi extends AppAccessApi {
  private readonly api = inject(TypedHttp);

  grants(): Observable<readonly GrantRow[]> {
    return this.api.get('/api/organization/app-access');
  }

  grant(request: GrantAccessRequest): Observable<unknown> {
    return this.api.post('/api/organization/app-access', request);
  }

  revoke(grantId: number): Observable<void> {
    return this.api.post('/api/organization/app-access/{grantId}/revoke', undefined as never, {
      path: { grantId },
    });
  }
}

@Injectable()
export class HttpNotificationsApi extends NotificationsApi {
  private readonly api = inject(TypedHttp);

  list(): Observable<readonly NotificationItem[]> {
    return this.api.get('/api/notifications');
  }

  unreadCount(): Observable<number> {
    return this.api.get('/api/notifications/unread-count').pipe(map((row) => row.count ?? 0));
  }

  markAllRead(): Observable<void> {
    return this.api.post('/api/notifications/mark-read', undefined as never);
  }
}

@Injectable()
export class HttpDashboardApi extends DashboardApi {
  private readonly api = inject(TypedHttp);

  summary(): Observable<DashboardSummary> {
    return this.api.get('/api/reports/dashboard');
  }

  /**
   * Several calls, one badge set.
   *
   * `forkJoin` rather than separate resources so the badges appear together: a
   * nav bar whose counts arrive one at a time reads as broken even when every
   * number is right.
   */
  navBadges(): Observable<NavBadges> {
    return forkJoin({
      dashboard: this.api.get('/api/reports/dashboard'),
      unread: this.api.get('/api/notifications/unread-count'),
      sap: this.api.get('/api/sap/summary'),
    }).pipe(
      map(
        ({ dashboard, unread, sap }): NavBadges => ({
          unreadNotifications: unread.count ?? 0,
          pendingAllocations: dashboard.pendingApprovals ?? 0,
          openTickets: dashboard.openRequests ?? 0,
          expiringContracts: dashboard.contractsExpiringSoon ?? 0,
          deviceAlerts: dashboard.staleAgents ?? 0,
          unregisteredDevices: dashboard.unregisteredDevices ?? 0,
          failedSapSyncs: sap.failedCount ?? 0,
        }),
      ),
    );
  }
}

@Injectable()
export class HttpReportsApi extends ReportsApi {
  private readonly api = inject(TypedHttp);

  ageing(): Observable<readonly AgeingBand[]> {
    return this.api.get('/api/reports/ageing');
  }

  unmapped(): Observable<readonly UnmappedAsset[]> {
    return this.api.get('/api/reports/unmapped');
  }

  expiryDue(withinDays: number): Observable<readonly ExpiryDue[]> {
    return this.api.get('/api/reports/expiry-due', { query: { withinDays } });
  }

  pendingVerification(): Observable<readonly PendingVerification[]> {
    return this.api.get('/api/reports/pv-pending');
  }

  verificationCompletion(): Observable<readonly VerificationCompletion[]> {
    return this.api.get('/api/reports/pv-completion');
  }

  activeAllocations(): Observable<readonly ActiveAllocation[]> {
    return this.api.get('/api/reports/active-allocations');
  }

  assetValue(): Observable<readonly AssetValueRow[]> {
    return this.api.get('/api/reports/asset-value');
  }

  customFieldBreakdown(definitionId: number): Observable<readonly CustomFieldBreakdown[]> {
    return this.api.get('/api/reports/custom-field/{definitionId}', { path: { definitionId } });
  }

  idleAssets(idleDays: number): Observable<readonly IdleAsset[]> {
    return this.api.get('/api/reports/idle-assets', { query: { idleDays } });
  }

  staleAgents(): Observable<readonly StaleAgent[]> {
    return this.api.get('/api/reports/stale-agents');
  }

  healthAlerts(): Observable<readonly HealthAlertRow[]> {
    return this.api.get('/api/reports/health-alerts');
  }

  softwareCompliance(): Observable<readonly SoftwareComplianceRow[]> {
    return this.api.get('/api/reports/software-compliance');
  }
}

@Injectable()
export class HttpSapApi extends SapApi {
  private readonly api = inject(TypedHttp);

  logs(failedOnly: boolean): Observable<readonly SyncLogRow[]> {
    return this.api.get('/api/sap/logs', { query: { failedOnly } });
  }

  summary(): Observable<SyncSummary> {
    return this.api.get('/api/sap/summary');
  }

  pull(): Observable<unknown> {
    return this.api.post('/api/sap/pull', undefined as never);
  }

  drain(): Observable<unknown> {
    return this.api.post('/api/sap/drain', undefined as never);
  }

  retry(logId: number): Observable<void> {
    return this.api.post('/api/sap/logs/{logId}/retry', undefined as never, { path: { logId } });
  }
}

@Injectable()
export class HttpDevicesApi extends DevicesApi {
  private readonly api = inject(TypedHttp);

  health(): Observable<readonly DeviceRow[]> {
    return this.api.get('/api/devices');
  }

  discovered(pendingOnly: boolean): Observable<readonly DiscoveredDeviceRow[]> {
    return this.api.get('/api/devices/discovered', { query: { pendingOnly } });
  }

  link(deviceId: number, assetId: number): Observable<void> {
    return this.api.post(
      '/api/devices/discovered/{deviceId}/link',
      { assetId },
      { path: { deviceId } },
    );
  }

  register(deviceId: number, request: RegisterDeviceRequest): Observable<unknown> {
    return this.api.post('/api/devices/discovered/{deviceId}/register', request, {
      path: { deviceId },
    });
  }

  ignore(deviceId: number): Observable<void> {
    return this.api.post('/api/devices/discovered/{deviceId}/ignore', undefined as never, {
      path: { deviceId },
    });
  }

  issueKey(keyName: string): Observable<IssuedKeyResponse> {
    return this.api.post('/api/devices/keys', keyName);
  }

  revokeKey(keyId: number): Observable<void> {
    return this.api.post('/api/devices/keys/{keyId}/revoke', undefined as never, {
      path: { keyId },
    });
  }
}

@Injectable()
export class HttpSoftwareCatalogApi extends SoftwareCatalogApi {
  private readonly api = inject(TypedHttp);

  list(includeInactive: boolean): Observable<readonly SoftwareCatalogRow[]> {
    return this.api.get('/api/software-catalog', { query: { includeInactive } });
  }

  create(request: SoftwareCatalogRequest): Observable<SoftwareCatalogRow> {
    return this.api.post('/api/software-catalog', request);
  }

  update(entryId: number, request: SoftwareCatalogRequest): Observable<void> {
    return this.api.put('/api/software-catalog/{entryId}', request, { path: { entryId } });
  }

  deactivate(entryId: number): Observable<void> {
    return this.api.delete('/api/software-catalog/{entryId}', { path: { entryId } });
  }
}

@Injectable()
export class HttpSettingsApi extends SettingsApi {
  private readonly api = inject(TypedHttp);

  emailProfiles(): Observable<readonly EmailProfileRow[]> {
    return this.api.get('/api/settings/email');
  }

  createEmailProfile(request: SaveEmailProfileRequest): Observable<EmailProfileRow> {
    return this.api.post('/api/settings/email', request);
  }

  updateEmailProfile(profileId: number, request: SaveEmailProfileRequest): Observable<void> {
    return this.api.put('/api/settings/email/{profileId}', request, { path: { profileId } });
  }

  setDefaultEmailProfile(profileId: number): Observable<void> {
    return this.api.post('/api/settings/email/{profileId}/default', undefined as never, {
      path: { profileId },
    });
  }

  sendTestEmail(profileId: number, toAddress: string): Observable<void> {
    return this.api.post(
      '/api/settings/email/{profileId}/test',
      { toAddress },
      { path: { profileId } },
    );
  }
}
