/**
 * The wire contract, in one file.
 *
 * Every shape here mirrors a record the API already returns
 * (`src/Backend/AMS.Api/Modules/&#42;/Features/&#42;&#42;`) or, where a screen in the design
 * runs ahead of the backend, the shape the design prototype's handoff block specifies.
 * Anything in the second group carries a `// pending:` note naming the endpoint
 * it is waiting for, so the gap is visible rather than discovered.
 *
 * Enums cross the wire as their **names**, not their ordinals: the API registers
 * `JsonStringEnumConverter`. They are therefore modelled as string unions with a
 * companion const object, so `RequestKind.AssetIssue` still reads like an enum
 * at the call site while the value that is actually serialised is `"AssetIssue"`.
 *
 * That shape is not a stylistic preference. A numeric enum would put `1` on the
 * wire, the model binder would reject it, and the failure would arrive as a
 * generic 400 on one form rather than as a type error anywhere — the most
 * expensive kind of contract drift, because nothing points at the cause.
 */

/* ------------------------------------------------------------------ identity */

export interface SignInRequest {
  readonly username: string;
  readonly password: string;
}

/**
 * The response to both `POST /api/identity/login` and
 * `POST /api/identity/mfa/verify`.
 *
 * When `mfaRequired` is true the `token` is not usable: the real token comes
 * from the verify call, exchanged for `challengeToken`. The challenge token has
 * its own audience (`ams-mfa-challenge`) and is rejected everywhere else by
 * default, so storing it as a session would fail every subsequent request.
 */
export interface SignInResponse {
  readonly token: string;
  readonly expiresOnUtc: string;
  readonly displayName: string;
  readonly roles: readonly string[];
  readonly capabilities: readonly string[];
  readonly branchIds: readonly number[];
  readonly hasAllBranches: boolean;
  readonly mustChangePassword: boolean;
  readonly mfaRequired: boolean;
  readonly challengeToken: string | null;
}

export interface MfaVerifyRequest {
  readonly challengeToken: string;
  readonly code: string;
}

export interface MfaEnrollmentResponse {
  readonly secret: string;
  /** `otpauth://` URI the authenticator app consumes; rendered as the QR. */
  readonly provisioningUri: string;
}

export interface MfaConfirmRequest {
  readonly code: string;
}

export interface RecoveryCodesResponse {
  readonly codes: readonly string[];
}

/* -------------------------------------------------------------------- assets */

export interface AssetListItem {
  readonly id: number;
  readonly assetNumber: string;
  readonly assetName: string;
  readonly categoryName: string;
  readonly locationName: string | null;
  readonly holderName: string | null;
  readonly statusName: string;
  readonly serialNumber: string | null;
}

export interface AssetListPage {
  readonly items: readonly AssetListItem[];
  readonly totalCount: number;
}

export interface AssetQuery {
  readonly status?: string;
  readonly search?: string;
  readonly skip?: number;
  readonly take?: number;
}

/** pending: `GET /api/assets/{id}` — the drawer's spec list. */
export interface AssetDetail extends AssetListItem {
  readonly purchaseCost: number | null;
  readonly qrCodeValue: string;
  /** Latest physical-verification result for the open cycle, when there is one. */
  readonly verificationCondition: string | null;
  readonly verifiedBy: string | null;
}

/** pending: `GET /api/assets/{id}/events`. Append-only, newest first. */
export interface AssetEventItem {
  readonly occurredOnUtc: string;
  readonly eventType: string;
  readonly description: string;
}

/** pending: `POST /api/assets`. */
export interface CreateAssetRequest {
  readonly assetName: string;
  readonly categoryName: string;
  readonly locationId: number;
  readonly serialNumber: string | null;
  readonly purchaseCost: number | null;
}

/* ------------------------------------------------------- custom field engine */

export type CustomFieldType =
  | 'Text'
  | 'Number'
  | 'Percentage'
  | 'Date'
  | 'Boolean'
  | 'Dropdown';

/** pending: `GET /api/custom-fields?categoryName=`. */
export interface CustomFieldDefinition {
  readonly id: number;
  readonly categoryName: string;
  readonly fieldName: string;
  readonly fieldType: CustomFieldType;
  readonly isRequired: boolean;
}

export interface CreateCustomFieldRequest {
  readonly categoryName: string;
  readonly fieldName: string;
  readonly fieldType: CustomFieldType;
  readonly isRequired: boolean;
}

/* --------------------------------------------------------------- allocations */

export interface AllocationListItem {
  readonly id: number;
  readonly assetId: number;
  readonly assetNumber: string;
  readonly assetName: string;
  readonly employeeName: string;
  readonly allocatedOnUtc: string;
  readonly expectedReturnDate: string | null;
  readonly status: string;
  readonly isOverdue: boolean;
}

export interface PendingApproval {
  readonly id: number;
  readonly assetNumber: string;
  readonly assetName: string;
  readonly employeeName: string;
  readonly requestedOnUtc: string;
}

export interface RequestAllocationRequest {
  readonly assetId: number;
  readonly employeeId: number;
  readonly expectedReturnDate: string | null;
}

export interface AllocationDecisionRequest {
  readonly remarks: string | null;
}

/* ---------------------------------------------- acknowledgements & site map */

export type AcknowledgementStatus =
  | 'NotGenerated'
  | 'PendingSignature'
  | 'PendingManagerApproval'
  | 'Completed';

/** pending: `GET /api/acks`. */
export interface AcknowledgementListItem {
  readonly id: number;
  readonly assetLabel: string;
  readonly employeeName: string;
  readonly status: AcknowledgementStatus;
}

/** pending: `GET /api/customer-sites`. */
export interface CustomerSite {
  readonly id: number;
  readonly siteName: string;
  readonly city: string;
  readonly mappedAssetCount: number;
}

/* --------------------------------------------------------------- servicedesk */

export const RequestKind = {
  SupportTicket: 'SupportTicket',
  AssetIssue: 'AssetIssue',
  NewService: 'NewService',
} as const;

export type RequestKind = (typeof RequestKind)[keyof typeof RequestKind];

export const RequestPriority = {
  Low: 'Low',
  Medium: 'Medium',
  High: 'High',
  Critical: 'Critical',
} as const;

export type RequestPriority = (typeof RequestPriority)[keyof typeof RequestPriority];

export interface RequestListItem {
  readonly id: number;
  readonly requestNumber: string;
  readonly kind: string;
  readonly subject: string;
  readonly priority: string;
  readonly requesterName: string;
  readonly assigneeName: string | null;
  readonly status: string;
  readonly isClosed: boolean;
  readonly createdOnUtc: string;
  readonly ageInHours: number;
}

export interface RequestHistoryEntry {
  readonly occurredOnUtc: string;
  readonly entryText: string;
  readonly performedBy: string;
}

export interface CreateRequestRequest {
  readonly kind: RequestKind;
  readonly subject: string;
  readonly description: string | null;
  readonly priority: RequestPriority;
  readonly assetId: number | null;
  readonly onBehalfOfEmployeeId: number | null;
}

/* ----------------------------------------------------------------- movements */

export interface MovementListItem {
  readonly id: number;
  readonly assetNumber: string;
  readonly assetName: string;
  readonly movementType: string;
  readonly fromLocationName: string;
  readonly toLocationName: string;
  readonly courier: string | null;
  readonly trackingNumber: string | null;
  readonly status: string;
  readonly shippedOnUtc: string;
}

/* ----------------------------------------------------------------- transfers */

export const TransferType = {
  Employee: 'Employee',
  Department: 'Department',
  Branch: 'Branch',
  CostCenter: 'CostCenter',
} as const;

export type TransferType = (typeof TransferType)[keyof typeof TransferType];

export interface TransferListItem {
  readonly id: number;
  readonly assetNumber: string;
  readonly assetName: string;
  readonly transferType: string;
  readonly from: string;
  readonly to: string;
  readonly status: string;
  readonly requestedOnUtc: string;
}

export interface CreateTransferRequest {
  readonly assetId: number;
  readonly transferType: TransferType;
  readonly toEmployeeId: number | null;
  readonly toDepartmentId: number | null;
  readonly toLocationId: number | null;
  readonly toCostCenter: string | null;
  readonly remarks: string | null;
}

/* -------------------------------------------------------------- verification */

export type VerificationCondition = 'Good' | 'Repair' | 'Scrap' | 'Missing';

/** `GET /api/verification/cycle` — the active cycle and its progress. */
export interface VerificationCycle {
  readonly cycleId: number;
  readonly cycleName: string;
  readonly verifiedCount: number;
  readonly totalCount: number;
}

/**
 * `GET /api/verification/assets`.
 *
 * `qrCodeValue` is carried so a scan resolves the way the Verification module
 * judges it. The mobile app caches this roster and matches on the device — which
 * is what lets it work in the stock rooms where verification actually happens
 * and coverage does not.
 */
export interface VerificationRow {
  readonly assetId: number;
  readonly assetNumber: string;
  readonly assetName: string;
  readonly holderName: string | null;
  readonly locationName: string | null;
  readonly isVerified: boolean;
  readonly condition: VerificationCondition | null;
  readonly verifiedOnUtc: string | null;
  readonly qrCodeValue: string | null;
}

/**
 * `POST /api/verification`.
 *
 * The evidence fields are optional here and mandatory in spirit: the mobile
 * capture flow fills GPS, photo and the scanned QR value, and this desktop
 * fallback sends condition alone. Modelling them as nullable rather than
 * omitting them keeps one request type for both callers, so the desktop screen
 * cannot quietly diverge from what the app sends.
 */
export interface RecordVerificationRequest {
  readonly assetId: number;
  readonly cycleId: number;
  readonly condition: VerificationCondition;
  readonly scannedQrValue: string | null;
  readonly gpsLatitude: number | null;
  readonly gpsLongitude: number | null;
  readonly photoPath: string | null;
  readonly serialVerified: boolean;
  readonly remarks: string | null;
}

/** `POST /api/verification/photo` — multipart, returns where the image landed. */
export interface PhotoUploadResponse {
  readonly photoPath: string;
}

/* ----------------------------------------------------------------- contracts */

export const ContractType = {
  AMC: 'AMC',
  License: 'License',
  Lease: 'Lease',
  Support: 'Support',
} as const;

export type ContractType = (typeof ContractType)[keyof typeof ContractType];

export interface ContractListItem {
  readonly id: number;
  readonly contractNumber: string;
  readonly contractName: string;
  readonly contractType: string;
  readonly vendorName: string | null;
  readonly startDate: string;
  readonly endDate: string;
  readonly daysToExpiry: number;
  readonly contractValue: number | null;
  readonly coveredAssetCount: number;
  readonly autoRenew: boolean;
  readonly renewalCount: number;
}

export interface CreateContractRequest {
  readonly contractNumber: string;
  readonly contractName: string;
  readonly contractType: ContractType;
  readonly vendorId: number | null;
  readonly startDate: string;
  readonly endDate: string;
  readonly contractValue: number | null;
  readonly autoRenew: boolean;
}

/* -------------------------------------------------------------- organization */

export interface LocationListItem {
  readonly id: number;
  readonly locationCode: string;
  readonly locationName: string;
  readonly isHeadOffice: boolean;
  readonly isActive: boolean;
  readonly assetCount: number;
}

export interface DepartmentListItem {
  readonly id: number;
  readonly departmentName: string;
  readonly isActive: boolean;
}

export interface VendorListItem {
  readonly id: number;
  readonly vendorName: string;
  readonly contactPerson: string | null;
  readonly phone: string | null;
}

export interface EmployeeListItem {
  readonly id: number;
  readonly employeeCode: string;
  readonly fullName: string;
  readonly departmentName: string | null;
  readonly locationName: string | null;
  readonly reportingManagerName: string | null;
  readonly heldAssetCount: number;
}

/* --------------------------------------------------------------- app access */

/** pending: `GET /api/app-grants`. */
export interface AppGrantListItem {
  readonly id: number;
  readonly employeeName: string;
  readonly applicationName: string;
  readonly appLogin: string;
  readonly grantedOn: string;
  readonly revokedOn: string | null;
}

export interface GrantAppAccessRequest {
  readonly employeeId: number;
  readonly applicationId: number;
}

export interface ApplicationListItem {
  readonly id: number;
  readonly applicationName: string;
}

/* ------------------------------------------------------------- notifications */

/** pending: `GET /api/notifications`. */
export interface NotificationItem {
  readonly id: number;
  readonly text: string;
  readonly createdOnUtc: string;
  readonly isRead: boolean;
  /** Angular route this notification deep-links to, when it has one. */
  readonly link: string | null;
}

/* ------------------------------------------------------ dashboard & reports */

/** pending: `GET /api/dashboard/summary` (single row from vw_DashboardSummary). */
export interface DashboardSummary {
  readonly activeAssetCount: number;
  readonly allocatedCount: number;
  readonly openTicketCount: number;
  readonly expiringContractCount: number;
  readonly verificationPendingCount: number;
}

/** pending: `GET /api/dashboard/nav-badges` — one call, one row. */
export interface NavBadges {
  readonly pendingAllocations: number;
  readonly openTickets: number;
  readonly inTransitMovements: number;
  readonly requestedTransfers: number;
  readonly expiringContracts: number;
  readonly openAcknowledgements: number;
  readonly deviceAlerts: number;
  readonly failedSapSyncs: number;
  readonly unreadNotifications: number;
}

export interface ReportSeriesPoint {
  readonly label: string;
  readonly value: number;
}

/** pending: `GET /api/reports/{name}` over the reporting views. */
export interface ReportSeries {
  readonly name: string;
  readonly title: string;
  readonly points: readonly ReportSeriesPoint[];
}

/* ---------------------------------------------------------------------- SAP */

/** pending: `GET /api/sap/logs`. */
export interface SapSyncLogItem {
  readonly id: number;
  readonly occurredOnUtc: string;
  readonly direction: 'Inbound' | 'Outbound';
  readonly syncType: string;
  readonly status: 'Success' | 'Failed';
  readonly message: string;
}

/* ----------------------------------------------------------------- discovery */

/** pending: `GET /api/devices/health`. */
export interface DeviceHealthItem {
  readonly id: number;
  readonly hostName: string;
  readonly assetNumber: string | null;
  readonly cpuPercent: number;
  readonly memoryPercent: number;
  readonly diskPercent: number;
  readonly lastSeenLabel: string;
  readonly isStale: boolean;
}

/** pending: `GET /api/devices/discovered`. */
export interface DiscoveredDeviceItem {
  readonly id: number;
  readonly hostName: string;
  readonly serialNumber: string;
  readonly operatingSystem: string;
  readonly status: 'Pending' | 'Linked' | 'Registered' | 'Ignored';
}

/* ------------------------------------------------------------------ settings */

/** pending: `GET /api/email-settings`. */
export interface SmtpProfile {
  readonly id: number;
  readonly profileName: string;
  readonly host: string;
  readonly fromAddress: string;
  readonly isDefault: boolean;
}

/** pending: `GET /api/request-categories`. */
export interface RequestCategory {
  readonly id: number;
  readonly categoryName: string;
}
