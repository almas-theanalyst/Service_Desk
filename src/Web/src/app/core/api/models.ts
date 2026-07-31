import type { components } from './generated/ams-api';

/**
 * Every server shape the app renders, as aliases of the generated types.
 *
 * Nothing here is transcribed by hand any more, and that is the point. The
 * previous version of this file was a second, independent copy of the API's
 * contract, and it drifted: twenty-five calls against routes that had never
 * existed, while eighty-nine real endpoints went unused. Nobody noticed,
 * because the app ran on mocks that agreed with the transcription rather than
 * with the server.
 *
 * Regenerate with `npm run api:types` against a running API. A field the server
 * renames now breaks the build here rather than rendering blank in a grid.
 */
type Schemas = components['schemas'];

/* ---------------------------------------------------------------- identity */

export type SignInRequest = Schemas['SignInRequest'];
export type SignInResponse = Schemas['SignInResponse'];
export type MfaVerifyRequest = Schemas['MfaVerifyRequest'];
export type MfaConfirmRequest = Schemas['MfaConfirmRequest'];
export type MfaEnrollmentResponse = Schemas['MfaEnrollmentResponse'];
export type RecoveryCodesResponse = Schemas['RecoveryCodesResponse'];
export type ChangePasswordRequest = Schemas['ChangePasswordRequest'];
export type UserRow = Schemas['UserRow'];
export type RoleDetail = Schemas['RoleDetail'];
export type CapabilityDetail = Schemas['CapabilityDetail'];
export type CreateUserRequest = Schemas['CreateUserRequest'];
export type CreateRoleRequest = Schemas['CreateRoleRequest'];
export type SetBranchesRequest = Schemas['SetBranchesRequest'];
export type SetOverrideRequest = Schemas['SetOverrideRequest'];
export type ResetPasswordRequest = Schemas['ResetPasswordRequest'];
export type RoleCapabilityRequest = Schemas['RoleCapabilityRequest'];
export type RoleMembershipRequest = Schemas['RoleMembershipRequest'];

/* ------------------------------------------------------------------ assets */

export type AssetListPage = Schemas['AssetListPage'];
export type AssetListItem = Schemas['AssetListItem'];
export type AssetDetail = Schemas['AssetDetail'];
export type TimelineEntry = Schemas['TimelineEntry'];
export type CreateAssetRequest = Schemas['CreateAssetRequest'];
export type CreatedAsset = Schemas['CreatedAsset'];
export type UpdateAssetRequest = Schemas['UpdateAssetRequest'];
export type ScrapAssetRequest = Schemas['ScrapAssetRequest'];
export type QrLabel = Schemas['QrLabel'];
export type AssetCategoryRow = Schemas['AssetCategoryRow'];
export type AssetStatusRow = Schemas['AssetStatusRow'];
export type QrAssignment = Schemas['QrAssignment'];

/**
 * The asset grid's filter.
 *
 * Mirrors `ListAssets`' query parameters. Declared by hand only because a query
 * object is easier to pass around than the generated
 * `operations['ListAssets']['parameters']['query']`; the compiler still checks
 * it against that type where the call is made.
 */
export interface AssetQuery {
  readonly status?: string;
  readonly search?: string;
  readonly skip?: number;
  readonly take?: number;
}

/** An asset's timeline entry. The detail response already carries these. */
export type AssetEventItem = TimelineEntry;

/* ----------------------------------------------------------- custom fields */

export type CustomFieldDetail = Schemas['CustomFieldDetail'];
export type CustomFieldType = Schemas['CustomFieldType'];
export type SaveCustomFieldRequest = Schemas['SaveCustomFieldRequest'];
export type AddOptionRequest = Schemas['AddOptionRequest'];
export type SetCustomValuesRequest = Schemas['SetCustomValuesRequest'];

/* ------------------------------------------------------------- allocations */

export type AllocationListItem = Schemas['AllocationListItem'];
export type PendingApproval = Schemas['PendingApproval'];
export type RequestAllocationRequest = Schemas['RequestAllocationRequest'];
export type AllocationDecisionRequest = Schemas['AllocationDecisionRequest'];
export type AcknowledgementRow = Schemas['AcknowledgementRow'];
export type SignAcknowledgementRequest = Schemas['SignAcknowledgementRequest'];
export type SiteRow = Schemas['SiteRow'];
export type SaveSiteRequest = Schemas['SaveSiteRequest'];
export type MapAssetRequest = Schemas['MapAssetRequest'];

/* ------------------------------------------------------------ service desk */

export type RequestListItem = Schemas['RequestListItem'];
export type RequestHistoryEntry = Schemas['RequestHistoryEntry'];
export type CreateRequestRequest = Schemas['CreateRequestRequest'];
export type RequestKind = Schemas['RequestKind'];
export type RequestPriority = Schemas['RequestPriority'];
export type AssignRequestBody = Schemas['AssignRequestBody'];
export type TransitionBody = Schemas['TransitionBody'];
export type RequestCategoryRow = Schemas['RequestCategoryRow'];
export type RequestSubCategoryRow = Schemas['RequestSubCategoryRow'];

/**
 * The enum values, as objects.
 *
 * The generated types give each enum as a string union, which is what crosses
 * the wire — the API registers `JsonStringEnumConverter`, so the name is the
 * value and an inserted member cannot silently shift an ordinal. These const
 * objects exist so a template can still write `RequestKind.AssetIssue` instead
 * of a bare `'AssetIssue'` that no rename would ever catch. Each shares its
 * type's name deliberately: TypeScript keeps the type and value namespaces
 * apart, so `RequestKind` is both the union and the lookup, and no call site
 * has to know which one it is asking for.
 */
export const RequestKind = {
  SupportTicket: 'SupportTicket',
  AssetIssue: 'AssetIssue',
  NewService: 'NewService',
} as const satisfies Record<string, RequestKind>;

export const RequestPriority = {
  Low: 'Low',
  Medium: 'Medium',
  High: 'High',
  Critical: 'Critical',
} as const satisfies Record<string, RequestPriority>;

export const ContractType = {
  AMC: 'AMC',
  Lease: 'Lease',
  License: 'License',
  Support: 'Support',
} as const satisfies Record<string, ContractType>;

export const TransferType = {
  Employee: 'Employee',
  Department: 'Department',
  Branch: 'Branch',
  CostCenter: 'CostCenter',
} as const satisfies Record<string, TransferType>;

export const MovementType = {
  Transfer: 'Transfer',
  HandoverToHO: 'HandoverToHO',
} as const satisfies Record<string, MovementType>;

export const WorkingCondition = {
  Good: 'Good',
  Repair: 'Repair',
  Scrap: 'Scrap',
  Missing: 'Missing',
} as const satisfies Record<string, WorkingCondition>;

/**
 * The moves a ticket can be pushed through.
 *
 * Each is its own endpoint rather than one call taking a target status, because
 * the rules differ per move — resolving needs a resolution, reopening does not,
 * closing is only legal from resolved. A single `transition(status)` would have
 * to re-derive all of that on the client.
 */
export const RequestTransitions = ['start', 'hold', 'resolve', 'close', 'reject', 'reopen'] as const;

export type RequestTransition = (typeof RequestTransitions)[number];

/* --------------------------------------------------- movements & transfers */

export type MovementListItem = Schemas['MovementListItem'];
export type MovementType = Schemas['MovementType'];
export type CreateMovementRequest = Schemas['CreateMovementRequest'];
export type CreatedMovement = Schemas['CreatedMovement'];
export type TransferListItem = Schemas['TransferListItem'];
export type TransferType = Schemas['TransferType'];
export type CreateTransferRequest = Schemas['CreateTransferRequest'];
export type TransferDecisionRequest = Schemas['TransferDecisionRequest'];

/* ------------------------------------------------------------ verification */

export type CycleProgress = Schemas['CycleProgress'];
export type CycleRow = Schemas['CycleRow'];
export type CreateCycleRequest = Schemas['CreateCycleRequest'];
export type VerificationRow = Schemas['VerificationRow'];
export type RecordVerificationRequest = Schemas['RecordVerificationRequest'];
export type WorkingCondition = Schemas['WorkingCondition'];
export type PhotoUploadResponse = Schemas['PhotoUploadResponse'];

/* --------------------------------------------------------------- contracts */

export type ContractListItem = Schemas['ContractListItem'];
export type ContractDetail = Schemas['ContractDetail'];
export type ContractType = Schemas['ContractType'];
export type CoveredAsset = Schemas['CoveredAsset'];
export type CreateContractRequest = Schemas['CreateContractRequest'];
export type UpdateContractRequest = Schemas['UpdateContractRequest'];
export type LinkAssetsRequest = Schemas['LinkAssetsRequest'];

/* ------------------------------------------------------------ organisation */

export type LocationListItem = Schemas['LocationListItem'];
export type DepartmentListItem = Schemas['DepartmentListItem'];
export type VendorListItem = Schemas['VendorListItem'];
export type EmployeeListItem = Schemas['EmployeeListItem'];
export type SaveLocationRequest = Schemas['SaveLocationRequest'];
export type SaveDepartmentRequest = Schemas['SaveDepartmentRequest'];
export type SaveVendorRequest = Schemas['SaveVendorRequest'];
export type SaveEmployeeRequest = Schemas['SaveEmployeeRequest'];
export type SaveApplicationRequest = Schemas['SaveApplicationRequest'];
export type CreatedLookup = Schemas['CreatedLookup'];
export type CreatedEmployee = Schemas['CreatedEmployee'];
export type GrantRow = Schemas['GrantRow'];
export type ApplicationRow = Schemas['ApplicationRow'];
export type GrantAccessRequest = Schemas['GrantAccessRequest'];

/* ----------------------------------------------------------- notifications */

export type NotificationItem = Schemas['NotificationItem'];
export type UnreadCount = Schemas['UnreadCount'];

/* --------------------------------------------------------------- reporting */

export type DashboardSummary = Schemas['DashboardSummary'];
export type AgeingBand = Schemas['AgeingBand'];
export type UnmappedAsset = Schemas['UnmappedAsset'];
export type ExpiryDue = Schemas['ExpiryDue'];
export type PendingVerification = Schemas['PendingVerification'];
export type VerificationCompletion = Schemas['VerificationCompletion'];
export type ActiveAllocation = Schemas['ActiveAllocation'];
export type AssetValueRow = Schemas['AssetValueRow'];
export type CustomFieldBreakdown = Schemas['CustomFieldBreakdown'];
export type IdleAsset = Schemas['IdleAsset'];
export type StaleAgent = Schemas['StaleAgent'];
export type HealthAlertRow = Schemas['HealthAlertRow'];
export type SoftwareComplianceRow = Schemas['SoftwareComplianceRow'];

/* --------------------------------------------------------------- discovery */

export type DeviceRow = Schemas['DeviceRow'];
export type DiscoveredDeviceRow = Schemas['DiscoveredDeviceRow'];
export type LinkDeviceRequest = Schemas['LinkDeviceRequest'];
export type RegisterDeviceRequest = Schemas['RegisterDeviceRequest'];
export type IssuedKeyResponse = Schemas['IssuedKeyResponse'];
export type SoftwareCatalogRow = Schemas['SoftwareCatalogRow'];
export type SoftwareCatalogRequest = Schemas['SoftwareCatalogRequest'];

/* --------------------------------------------------------------------- sap */

export type SyncLogRow = Schemas['SyncLogRow'];
export type SyncSummary = Schemas['SyncSummary'];
export type SapPullResult = Schemas['SapPullResult'];
export type SapDrainResult = Schemas['SapDrainResult'];

/* ---------------------------------------------------------------- settings */

export type EmailProfileRow = Schemas['EmailProfileRow'];
export type SaveEmailProfileRequest = Schemas['SaveEmailProfileRequest'];
export type SendTestEmailRequest = Schemas['SendTestEmailRequest'];

/* -------------------------------------------------------------- nav badges */

/**
 * The counts beside the navigation items.
 *
 * Composed on the client from calls the app already makes, rather than served
 * as one endpoint: the numbers come from three different modules, and a single
 * badge route would be a fourth place that has to know about all of them — the
 * sort of convenience endpoint that quietly becomes the most-coupled thing in
 * the system.
 */
export interface NavBadges {
  readonly unreadNotifications: number;
  readonly pendingAllocations: number;
  readonly openTickets: number;
  readonly expiringContracts: number;
  readonly deviceAlerts: number;
  readonly unregisteredDevices: number;
  readonly failedSapSyncs: number;
}
