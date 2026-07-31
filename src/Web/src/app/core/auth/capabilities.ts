/**
 * The capability vocabulary, mirrored from
 * `src/Backend/AMS.Api/Common/Auth/Capabilities.cs`.
 *
 * Mirrored, not invented: a guard that checks a string the server has never
 * heard of hides a screen nobody is actually forbidden from, and — worse —
 * a typo'd constant silently *shows* one. These are the only capability strings
 * the client may name.
 *
 * Client-side checks are cosmetic. The server re-checks every request against
 * the signed token, and that is the check that counts. This exists so a user is
 * not routed to a screen whose every call returns 403, which reads as a broken
 * application rather than as a permission they do not hold.
 */
export const Capabilities = {
  assetView: 'asset.view',
  assetEdit: 'asset.edit',
  assetScrap: 'asset.scrap',
  allocationView: 'allocation.view',
  allocationApprove: 'allocation.approve',
  allocationRequestReturn: 'allocation.request-return',
  requestView: 'request.view',
  requestCreate: 'request.create',
  requestAssign: 'request.assign',
  movementView: 'movement.view',
  movementCreate: 'movement.create',
  movementReceive: 'movement.receive',
  transferView: 'transfer.view',
  transferApprove: 'transfer.approve',
  verificationView: 'verification.view',
  verificationRecord: 'verification.record',
  verificationCycleManage: 'verification.cycle-manage',
  contractManage: 'contract.manage',
  organizationView: 'organization.view',
  organizationEdit: 'organization.edit',
  customFieldManage: 'custom-field.manage',
  appAccessManage: 'app-access.manage',
  reportView: 'report.view',
  sapManage: 'sap.manage',
  deviceView: 'device.view',
  deviceManage: 'device.manage',
  settingsManage: 'settings.manage',
  qrLabelPrint: 'qr-label.print',
  acknowledgementManage: 'acknowledgement.manage',
  userManage: 'user.manage',
} as const;

export type Capability = (typeof Capabilities)[keyof typeof Capabilities];
