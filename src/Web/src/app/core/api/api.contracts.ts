import { Observable } from 'rxjs';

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
} from './models';

/**
 * Every server call the client can make, as abstract classes.
 *
 * Abstract classes rather than `InjectionToken<Interface>` on purpose: the class
 * is both the DI token and the type, so a screen injects `AssetsApi` and cannot
 * tell — or accidentally depend on — which implementation it got. That is the
 * property the mock/live switch rests on (`api.providers.ts`).
 *
 * Reads return cold observables. Screens wrap them in `rxResource`, which gives
 * the signal-shaped loading/error/value state the app renders from without the
 * clients themselves having to know anything about change detection.
 */

export abstract class IdentityApi {
  abstract signIn(request: SignInRequest): Observable<SignInResponse>;
  abstract verifyMfa(request: MfaVerifyRequest): Observable<SignInResponse>;
  abstract enrollMfa(): Observable<MfaEnrollmentResponse>;
  abstract confirmMfa(request: MfaConfirmRequest): Observable<RecoveryCodesResponse>;
}

export abstract class AssetsApi {
  abstract list(query: AssetQuery): Observable<AssetListPage>;
  abstract get(assetId: number): Observable<AssetDetail>;
  abstract events(assetId: number): Observable<readonly AssetEventItem[]>;
  abstract create(request: CreateAssetRequest): Observable<void>;
  abstract scrap(assetId: number): Observable<void>;
}

export abstract class CustomFieldsApi {
  abstract list(categoryName: string): Observable<readonly CustomFieldDefinition[]>;
  abstract create(request: CreateCustomFieldRequest): Observable<void>;
  /** Retire, never delete: a definition in use has values pointing at it. */
  abstract retire(fieldId: number): Observable<void>;
}

export abstract class AllocationsApi {
  abstract list(): Observable<readonly AllocationListItem[]>;
  abstract mine(): Observable<readonly AllocationListItem[]>;
  abstract pending(): Observable<readonly PendingApproval[]>;
  abstract request(request: RequestAllocationRequest): Observable<void>;
  abstract approve(approvalId: number, request: AllocationDecisionRequest): Observable<void>;
  abstract reject(approvalId: number, request: AllocationDecisionRequest): Observable<void>;
  abstract requestReturn(allocationId: number): Observable<void>;
  abstract receiveReturn(allocationId: number): Observable<void>;
}

export abstract class AcknowledgementsApi {
  abstract list(): Observable<readonly AcknowledgementListItem[]>;
  /** Advances the state machine one step; the server decides what "next" is. */
  abstract advance(acknowledgementId: number): Observable<void>;
  abstract sites(): Observable<readonly CustomerSite[]>;
  abstract mapAsset(siteId: number, assetId: number): Observable<void>;
}

export abstract class ServiceDeskApi {
  abstract list(openOnly: boolean): Observable<readonly RequestListItem[]>;
  abstract history(requestId: number): Observable<readonly RequestHistoryEntry[]>;
  abstract create(request: CreateRequestRequest): Observable<string>;
  abstract assignToMe(requestId: number): Observable<void>;
  abstract transition(requestId: number, status: string): Observable<void>;
  abstract close(requestId: number): Observable<void>;
}

export abstract class MovementsApi {
  abstract list(): Observable<readonly MovementListItem[]>;
  abstract receive(movementId: number): Observable<void>;
}

export abstract class TransfersApi {
  abstract list(): Observable<readonly TransferListItem[]>;
  abstract create(request: CreateTransferRequest): Observable<void>;
  abstract approve(transferId: number): Observable<void>;
  abstract reject(transferId: number): Observable<void>;
  abstract complete(transferId: number): Observable<void>;
}

export abstract class VerificationApi {
  abstract currentCycle(): Observable<VerificationCycle>;
  abstract rows(cycleId: number): Observable<readonly VerificationRow[]>;
  abstract record(request: RecordVerificationRequest): Observable<void>;
  /**
   * Uploads the photograph and returns where it landed, to be stored against the
   * capture. Separate from `record` because the image is the largest part of a
   * capture and the mobile app queues the two independently — a verification
   * taken in a basement with no signal must not be blocked on the photo.
   */
  abstract uploadPhoto(
    cycleId: number,
    assetId: number,
    photo: File,
  ): Observable<PhotoUploadResponse>;
}

export abstract class ContractsApi {
  abstract list(): Observable<readonly ContractListItem[]>;
  abstract create(request: CreateContractRequest): Observable<void>;
  abstract renew(contractId: number, newEndDate: string): Observable<void>;
}

export abstract class OrganizationApi {
  abstract locations(): Observable<readonly LocationListItem[]>;
  abstract departments(): Observable<readonly DepartmentListItem[]>;
  abstract vendors(): Observable<readonly VendorListItem[]>;
  abstract employees(): Observable<readonly EmployeeListItem[]>;
  abstract addLocation(locationName: string): Observable<void>;
  abstract addDepartment(departmentName: string): Observable<void>;
  abstract toggleDepartment(departmentId: number): Observable<void>;
}

export abstract class AppAccessApi {
  abstract grants(): Observable<readonly AppGrantListItem[]>;
  abstract applications(): Observable<readonly ApplicationListItem[]>;
  abstract grant(request: GrantAppAccessRequest): Observable<void>;
  /** Sets RevokedOn. Rows are never deleted — offboarding is an audit trail. */
  abstract revoke(grantId: number): Observable<void>;
}

export abstract class NotificationsApi {
  abstract list(): Observable<readonly NotificationItem[]>;
  abstract markAllRead(): Observable<void>;
}

export abstract class DashboardApi {
  abstract summary(): Observable<DashboardSummary>;
  abstract navBadges(): Observable<NavBadges>;
  abstract reports(): Observable<readonly ReportSeries[]>;
}

export abstract class SapApi {
  abstract logs(): Observable<readonly SapSyncLogItem[]>;
  abstract runSync(): Observable<void>;
  abstract retry(logId: number): Observable<void>;
}

export abstract class DevicesApi {
  abstract health(): Observable<readonly DeviceHealthItem[]>;
  abstract discovered(): Observable<readonly DiscoveredDeviceItem[]>;
  abstract registerDiscovered(deviceId: number): Observable<void>;
  abstract ignoreDiscovered(deviceId: number): Observable<void>;
  abstract raiseTicket(deviceId: number): Observable<void>;
}

export abstract class SettingsApi {
  abstract smtpProfiles(): Observable<readonly SmtpProfile[]>;
  abstract setDefaultSmtpProfile(profileId: number): Observable<void>;
  abstract sendTestEmail(): Observable<void>;
  abstract requestCategories(): Observable<readonly RequestCategory[]>;
  abstract addRequestCategory(categoryName: string): Observable<void>;
  abstract removeRequestCategory(categoryId: number): Observable<void>;
}
