import { Observable } from 'rxjs';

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
} from './models';

/**
 * Every server call the client can make, as abstract classes.
 *
 * Abstract classes rather than `InjectionToken<Interface>` on purpose: the class
 * is both the DI token and the type, so a screen injects `AssetsApi` and gets
 * the implementation without naming it. A spec can still provide a stub for the
 * token, which is what keeps screens testable without a server.
 *
 * Reads return cold observables. Screens wrap them in `rxResource`, which gives
 * the signal-shaped loading/error/value state the app renders from, without the
 * clients having to know anything about change detection.
 *
 * Every signature here corresponds to a route that exists. That was not true of
 * the previous version — a quarter of it addressed routes the server had never
 * served — which is why the shapes are now generated rather than transcribed.
 */

export abstract class IdentityApi {
  abstract signIn(request: SignInRequest): Observable<SignInResponse>;
  abstract verifyMfa(request: MfaVerifyRequest): Observable<SignInResponse>;
  abstract enrollMfa(): Observable<MfaEnrollmentResponse>;
  abstract confirmMfa(request: MfaConfirmRequest): Observable<RecoveryCodesResponse>;
  abstract disableMfa(): Observable<void>;
  abstract regenerateRecoveryCodes(): Observable<RecoveryCodesResponse>;
  abstract changePassword(currentPassword: string, newPassword: string): Observable<void>;
}

/**
 * User, role and capability administration.
 *
 * Separate from {@link IdentityApi}, which is about the signed-in user's own
 * session. Everything here is somebody administering *other* people, gated on
 * `user.manage`, and mixing the two would put account creation behind the same
 * token that merely proves you are logged in.
 */
export abstract class IdentityAdminApi {
  abstract users(): Observable<readonly UserRow[]>;
  abstract createUser(request: CreateUserRequest): Observable<UserRow>;
  abstract lock(userId: number): Observable<void>;
  abstract unlock(userId: number): Observable<void>;
  /** Returns the temporary password, shown once and never retrievable again. */
  abstract resetPassword(userId: number, temporaryPassword: string): Observable<void>;
  abstract addRole(userId: number, roleId: number): Observable<void>;
  abstract removeRole(userId: number, roleId: number): Observable<void>;
  abstract setBranches(userId: number, request: SetBranchesRequest): Observable<void>;
  /** A per-user grant or deny that outranks whatever the roles say. */
  abstract setOverride(userId: number, request: SetOverrideRequest): Observable<void>;
  abstract clearOverride(userId: number, capability: string): Observable<void>;

  abstract roles(): Observable<readonly RoleDetail[]>;
  abstract createRole(request: CreateRoleRequest): Observable<RoleDetail>;
  abstract grantRoleCapability(roleId: number, capability: string): Observable<void>;
  abstract revokeRoleCapability(roleId: number, capability: string): Observable<void>;

  abstract capabilities(): Observable<readonly CapabilityDetail[]>;
}

export abstract class AssetsApi {
  abstract list(query: AssetQuery): Observable<AssetListPage>;
  abstract get(assetId: number): Observable<AssetDetail>;
  abstract byQr(qrValue: string): Observable<AssetDetail>;
  abstract create(request: CreateAssetRequest): Observable<unknown>;
  /**
   * Corrects an asset.
   *
   * Carries the rowVersion it was read with, so an edit against a stale copy is
   * refused rather than silently overwriting somebody else's change.
   */
  abstract update(assetId: number, request: UpdateAssetRequest): Observable<void>;
  abstract scrap(assetId: number, reason: string): Observable<void>;
  abstract customValues(assetId: number): Observable<Record<string, string>>;
  abstract setCustomValues(assetId: number, values: Record<string, string>): Observable<void>;
  abstract assignQr(assetId: number): Observable<QrAssignment>;
  abstract qrLabels(): Observable<readonly QrLabel[]>;

  /** The same labels as a print-ready PDF, laid out for adhesive sheet stock. */
  abstract qrLabelSheet(sheet: string, take: number): Observable<Blob>;
  /** Reference data every asset form needs; there is no other source for it. */
  abstract categories(): Observable<readonly AssetCategoryRow[]>;
  abstract statuses(): Observable<readonly AssetStatusRow[]>;
}

export abstract class CustomFieldsApi {
  abstract list(): Observable<readonly CustomFieldDetail[]>;
  abstract create(request: SaveCustomFieldRequest): Observable<CustomFieldDetail>;
  /** Retire, never delete: a definition in use has values pointing at it. */
  abstract retire(definitionId: number): Observable<void>;
  abstract addOption(definitionId: number, optionValue: string, displayOrder: number): Observable<void>;
}

export abstract class AllocationsApi {
  abstract list(): Observable<readonly AllocationListItem[]>;
  abstract mine(): Observable<readonly AllocationListItem[]>;
  abstract overdue(): Observable<readonly AllocationListItem[]>;
  abstract pending(): Observable<readonly PendingApproval[]>;
  abstract request(request: RequestAllocationRequest): Observable<unknown>;
  abstract approve(approvalId: number): Observable<void>;
  abstract reject(approvalId: number, request: AllocationDecisionRequest): Observable<void>;
  abstract requestReturn(allocationId: number): Observable<void>;
  abstract receiveReturn(allocationId: number): Observable<void>;
}

export abstract class AcknowledgementsApi {
  abstract list(): Observable<readonly AcknowledgementRow[]>;
  /**
   * The three real steps, not one "advance".
   *
   * The server has no single next-state call, and inventing one here would put
   * the decision about what "next" means on the client — which is exactly the
   * rule the server owns.
   */
  abstract generate(allocationId: number): Observable<unknown>;
  abstract sign(allocationId: number, signatureImagePath: string): Observable<void>;
  abstract approve(allocationId: number): Observable<void>;
  abstract sites(): Observable<readonly SiteRow[]>;
  abstract createSite(request: SaveSiteRequest): Observable<SiteRow>;
  abstract mapAsset(siteId: number, assetId: number): Observable<unknown>;
  abstract removeMapping(mappingId: number): Observable<void>;
}

export abstract class ServiceDeskApi {
  abstract list(openOnly: boolean): Observable<readonly RequestListItem[]>;
  abstract history(requestId: number): Observable<readonly RequestHistoryEntry[]>;
  abstract categories(): Observable<readonly RequestCategoryRow[]>;
  abstract create(request: CreateRequestRequest): Observable<string>;
  abstract assign(requestId: number, userId: number): Observable<void>;
  /** One endpoint per move; the server owns which are legal from where. */
  abstract transition(
    requestId: number,
    move: RequestTransition,
    notes: string | null,
  ): Observable<void>;
}

export abstract class MovementsApi {
  abstract list(): Observable<readonly MovementListItem[]>;
  abstract create(request: CreateMovementRequest): Observable<CreatedMovement>;
  abstract receive(movementId: number): Observable<void>;
}

export abstract class TransfersApi {
  abstract list(): Observable<readonly TransferListItem[]>;
  abstract create(request: CreateTransferRequest): Observable<unknown>;
  abstract approve(transferId: number): Observable<void>;
  abstract reject(transferId: number, reason: string): Observable<void>;
  abstract complete(transferId: number): Observable<void>;
  abstract cancel(transferId: number): Observable<void>;
}

export abstract class VerificationApi {
  abstract currentCycle(): Observable<CycleProgress>;
  abstract cycles(): Observable<readonly CycleRow[]>;
  abstract createCycle(request: CreateCycleRequest): Observable<CycleRow>;
  abstract closeCycle(cycleId: number): Observable<void>;
  abstract rows(): Observable<readonly VerificationRow[]>;
  abstract record(request: RecordVerificationRequest): Observable<unknown>;
  /**
   * Uploads the photograph and returns where it landed.
   *
   * Separate from `record` because the image is the largest part of a capture
   * and the mobile app queues the two independently — a verification taken in a
   * basement with no signal must not be blocked on the photo.
   */
  abstract uploadPhoto(photo: File): Observable<PhotoUploadResponse>;
}

export abstract class ContractsApi {
  abstract list(): Observable<readonly ContractListItem[]>;
  abstract get(contractId: number): Observable<ContractDetail>;
  abstract create(request: CreateContractRequest): Observable<unknown>;
  /** Carries the rowVersion, so a stale edit is refused rather than applied. */
  abstract update(contractId: number, request: UpdateContractRequest): Observable<void>;
  abstract delete(contractId: number): Observable<void>;
  abstract renew(contractId: number, newEndDate: string): Observable<void>;
  abstract linkAssets(contractId: number, assetIds: readonly number[]): Observable<void>;
  abstract unlinkAsset(contractId: number, assetId: number): Observable<void>;
}

export abstract class OrganizationApi {
  abstract locations(): Observable<readonly LocationListItem[]>;
  abstract departments(): Observable<readonly DepartmentListItem[]>;
  abstract vendors(): Observable<readonly VendorListItem[]>;
  abstract employees(): Observable<readonly EmployeeListItem[]>;
  abstract addLocation(locationCode: string, locationName: string): Observable<unknown>;
  abstract addDepartment(departmentName: string): Observable<unknown>;
  abstract toggleDepartment(departmentId: number): Observable<void>;
  abstract updateLocation(locationId: number, request: SaveLocationRequest): Observable<void>;
  abstract addVendor(request: SaveVendorRequest): Observable<CreatedLookup>;
  abstract updateVendor(vendorId: number, request: SaveVendorRequest): Observable<void>;
  abstract addEmployee(request: SaveEmployeeRequest): Observable<CreatedEmployee>;
  abstract updateEmployee(employeeId: number, request: SaveEmployeeRequest): Observable<void>;
  /** Deactivates rather than deletes: an employee's history outlives their account. */
  abstract deactivateEmployee(employeeId: number): Observable<void>;
  abstract addApplication(applicationName: string): Observable<CreatedLookup>;
  /** Master data the access screen offers; the same rows the org screen maintains. */
  abstract applications(): Observable<readonly ApplicationRow[]>;
}

export abstract class AppAccessApi {
  abstract grants(): Observable<readonly GrantRow[]>;
  abstract grant(request: GrantAccessRequest): Observable<unknown>;
  /** Sets RevokedOn. Rows are never deleted — offboarding is an audit trail. */
  abstract revoke(grantId: number): Observable<void>;
}

export abstract class NotificationsApi {
  abstract list(): Observable<readonly NotificationItem[]>;
  abstract unreadCount(): Observable<number>;
  abstract markAllRead(): Observable<void>;
}

export abstract class DashboardApi {
  abstract summary(): Observable<DashboardSummary>;
  /** Composed from several calls; there is no single badge endpoint by design. */
  abstract navBadges(): Observable<NavBadges>;
}

/**
 * The worklist reports.
 *
 * One method each rather than a generic `reports(name)`, because every one
 * returns a different shape and a screen rendering "some rows" cannot label a
 * column, format a currency or sort a date.
 */
export abstract class ReportsApi {
  abstract ageing(): Observable<readonly AgeingBand[]>;
  abstract unmapped(): Observable<readonly UnmappedAsset[]>;
  abstract expiryDue(withinDays: number): Observable<readonly ExpiryDue[]>;
  abstract pendingVerification(): Observable<readonly PendingVerification[]>;
  abstract verificationCompletion(): Observable<readonly VerificationCompletion[]>;
  abstract activeAllocations(): Observable<readonly ActiveAllocation[]>;
  abstract assetValue(): Observable<readonly AssetValueRow[]>;
  abstract customFieldBreakdown(definitionId: number): Observable<readonly CustomFieldBreakdown[]>;
  abstract idleAssets(idleDays: number): Observable<readonly IdleAsset[]>;
  abstract staleAgents(): Observable<readonly StaleAgent[]>;
  abstract healthAlerts(): Observable<readonly HealthAlertRow[]>;
  abstract softwareCompliance(): Observable<readonly SoftwareComplianceRow[]>;
}

export abstract class SapApi {
  abstract logs(failedOnly: boolean): Observable<readonly SyncLogRow[]>;
  abstract summary(): Observable<SyncSummary>;
  abstract pull(): Observable<unknown>;
  abstract drain(): Observable<unknown>;
  abstract retry(logId: number): Observable<void>;
}

export abstract class DevicesApi {
  abstract health(): Observable<readonly DeviceRow[]>;
  abstract discovered(pendingOnly: boolean): Observable<readonly DiscoveredDeviceRow[]>;
  abstract link(deviceId: number, assetId: number): Observable<void>;
  abstract register(deviceId: number, request: RegisterDeviceRequest): Observable<unknown>;
  abstract ignore(deviceId: number): Observable<void>;
  abstract issueKey(keyName: string): Observable<IssuedKeyResponse>;
  abstract revokeKey(keyId: number): Observable<void>;
}

export abstract class SoftwareCatalogApi {
  abstract list(includeInactive: boolean): Observable<readonly SoftwareCatalogRow[]>;
  abstract create(request: SoftwareCatalogRequest): Observable<SoftwareCatalogRow>;
  abstract update(entryId: number, request: SoftwareCatalogRequest): Observable<void>;
  abstract deactivate(entryId: number): Observable<void>;
}

export abstract class SettingsApi {
  abstract emailProfiles(): Observable<readonly EmailProfileRow[]>;
  abstract createEmailProfile(request: SaveEmailProfileRequest): Observable<EmailProfileRow>;
  abstract updateEmailProfile(profileId: number, request: SaveEmailProfileRequest): Observable<void>;
  abstract setDefaultEmailProfile(profileId: number): Observable<void>;
  abstract sendTestEmail(profileId: number, toAddress: string): Observable<void>;
}
