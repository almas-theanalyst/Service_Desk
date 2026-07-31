import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import type { Observable } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';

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
import { provideAmsApi } from '../api.providers';

/**
 * Every client method, against the route it actually puts on the wire.
 *
 * The compiler already guarantees the route exists and the body fits its shape.
 * What it cannot say is that `approve` calls the approve route rather than the
 * reject one, that `lock` is not `unlock`, or that two numbers went into the
 * body the right way round. All of those type-check, all of them fail only when
 * somebody opens the screen, and each is one character.
 *
 * So this is a table rather than prose — one row per method, asserting the verb,
 * the resolved URL and, where the client assembles a body rather than passing
 * one through, the body itself. It reads as a route manifest, which is what
 * makes a wrong row visible when somebody edits it.
 */

interface RouteCase {
  /** How the row reads in the run output: `assets.scrap`. */
  readonly name: string;
  readonly call: () => Observable<unknown>;
  readonly method: 'GET' | 'POST' | 'PUT' | 'DELETE';
  readonly url: string;
  /** Only where the client assembles the body; pass-through bodies are not restated. */
  readonly body?: unknown;
}

const identity = () => TestBed.inject(IdentityApi);
const identityAdmin = () => TestBed.inject(IdentityAdminApi);
const assets = () => TestBed.inject(AssetsApi);
const customFields = () => TestBed.inject(CustomFieldsApi);
const allocations = () => TestBed.inject(AllocationsApi);
const acknowledgements = () => TestBed.inject(AcknowledgementsApi);
const serviceDesk = () => TestBed.inject(ServiceDeskApi);
const movements = () => TestBed.inject(MovementsApi);
const transfers = () => TestBed.inject(TransfersApi);
const verification = () => TestBed.inject(VerificationApi);
const contracts = () => TestBed.inject(ContractsApi);
const organization = () => TestBed.inject(OrganizationApi);
const appAccess = () => TestBed.inject(AppAccessApi);
const notifications = () => TestBed.inject(NotificationsApi);
const dashboard = () => TestBed.inject(DashboardApi);
const reports = () => TestBed.inject(ReportsApi);
const sap = () => TestBed.inject(SapApi);
const devices = () => TestBed.inject(DevicesApi);
const softwareCatalog = () => TestBed.inject(SoftwareCatalogApi);
const settings = () => TestBed.inject(SettingsApi);

const CASES: readonly RouteCase[] = [
  /* -------------------------------------------------------------- identity */

  {
    name: 'identity.signIn',
    call: () => identity().signIn({ userName: 'vikram', password: 'secret' } as never),
    method: 'POST',
    url: '/api/identity/login',
  },
  {
    name: 'identity.verifyMfa',
    call: () => identity().verifyMfa({ challengeToken: 'ch', code: '123456' } as never),
    method: 'POST',
    url: '/api/identity/mfa/verify',
  },
  {
    name: 'identity.enrollMfa',
    call: () => identity().enrollMfa(),
    method: 'POST',
    url: '/api/identity/mfa/enroll',
  },
  {
    name: 'identity.confirmMfa',
    call: () => identity().confirmMfa({ code: '123456' } as never),
    method: 'POST',
    url: '/api/identity/mfa/confirm',
  },
  {
    name: 'identity.disableMfa',
    call: () => identity().disableMfa(),
    method: 'DELETE',
    url: '/api/identity/mfa',
  },
  {
    name: 'identity.regenerateRecoveryCodes',
    call: () => identity().regenerateRecoveryCodes(),
    method: 'POST',
    url: '/api/identity/mfa/recovery-codes',
  },
  {
    name: 'identity.changePassword',
    call: () => identity().changePassword('old-one', 'new-one'),
    method: 'POST',
    url: '/api/identity/change-password',
    // Both parameters are strings, so transposing them compiles — and locks
    // somebody out of their own account.
    body: { currentPassword: 'old-one', newPassword: 'new-one' },
  },

  /* -------------------------------------------------------- identity admin */

  {
    name: 'identityAdmin.users',
    call: () => identityAdmin().users(),
    method: 'GET',
    url: '/api/identity/users',
  },
  {
    name: 'identityAdmin.createUser',
    call: () => identityAdmin().createUser({ userName: 'asha' } as never),
    method: 'POST',
    url: '/api/identity/users',
  },
  {
    name: 'identityAdmin.lock',
    call: () => identityAdmin().lock(5),
    method: 'POST',
    url: '/api/identity/users/5/lock',
  },
  {
    name: 'identityAdmin.unlock',
    call: () => identityAdmin().unlock(5),
    method: 'POST',
    // One character from `lock`, and the two do opposite things to somebody's
    // ability to sign in.
    url: '/api/identity/users/5/unlock',
  },
  {
    name: 'identityAdmin.resetPassword',
    call: () => identityAdmin().resetPassword(5, 'Temp!2345'),
    method: 'POST',
    url: '/api/identity/users/5/reset-password',
    body: { temporaryPassword: 'Temp!2345' },
  },
  {
    name: 'identityAdmin.addRole',
    call: () => identityAdmin().addRole(5, 2),
    method: 'POST',
    url: '/api/identity/users/5/roles',
    // Two numbers: the user is the path and the role is the body. Read the
    // other way round this grants role 5 to user 2.
    body: { roleId: 2 },
  },
  {
    name: 'identityAdmin.removeRole',
    call: () => identityAdmin().removeRole(5, 2),
    method: 'DELETE',
    url: '/api/identity/users/5/roles/2',
  },
  {
    name: 'identityAdmin.setBranches',
    call: () => identityAdmin().setBranches(5, { branchIds: [1, 2], hasAllBranches: false } as never),
    method: 'PUT',
    url: '/api/identity/users/5/branches',
  },
  {
    name: 'identityAdmin.setOverride',
    call: () => identityAdmin().setOverride(5, { capability: 'asset.scrap' } as never),
    method: 'PUT',
    url: '/api/identity/users/5/overrides',
  },
  {
    name: 'identityAdmin.clearOverride',
    call: () => identityAdmin().clearOverride(5, 'asset.scrap'),
    method: 'DELETE',
    // The capability is a path segment with a dot in it; anything that mangles
    // it silently clears nothing.
    url: '/api/identity/users/5/overrides/asset.scrap',
  },
  {
    name: 'identityAdmin.roles',
    call: () => identityAdmin().roles(),
    method: 'GET',
    url: '/api/identity/roles',
  },
  {
    name: 'identityAdmin.createRole',
    call: () => identityAdmin().createRole({ roleName: 'Auditor' } as never),
    method: 'POST',
    url: '/api/identity/roles',
  },
  {
    name: 'identityAdmin.grantRoleCapability',
    call: () => identityAdmin().grantRoleCapability(2, 'asset.view'),
    method: 'POST',
    url: '/api/identity/roles/2/capabilities',
    body: { capability: 'asset.view' },
  },
  {
    name: 'identityAdmin.revokeRoleCapability',
    call: () => identityAdmin().revokeRoleCapability(2, 'asset.view'),
    method: 'DELETE',
    url: '/api/identity/roles/2/capabilities/asset.view',
  },
  {
    name: 'identityAdmin.capabilities',
    call: () => identityAdmin().capabilities(),
    method: 'GET',
    url: '/api/identity/capabilities',
  },

  /* ---------------------------------------------------------------- assets */

  {
    name: 'assets.list',
    call: () => assets().list({ take: 50, skip: 0 }),
    method: 'GET',
    url: '/api/assets?take=50&skip=0',
  },
  {
    name: 'assets.get',
    call: () => assets().get(3),
    method: 'GET',
    url: '/api/assets/3',
  },
  {
    name: 'assets.byQr',
    call: () => assets().byQr('LAP-0003'),
    method: 'GET',
    url: '/api/assets/by-qr/LAP-0003',
  },
  {
    name: 'assets.create',
    call: () => assets().create({ assetNumber: 'LAP-0003' } as never),
    method: 'POST',
    url: '/api/assets',
  },
  {
    name: 'assets.update',
    call: () => assets().update(3, { assetName: 'Latitude 5440' } as never),
    method: 'PUT',
    url: '/api/assets/3',
  },
  {
    name: 'assets.scrap',
    call: () => assets().scrap(3, 'Water damage'),
    method: 'POST',
    url: '/api/assets/3/scrap',
    // The server requires it: a scrapped asset with no stated cause is the row
    // an auditor asks about first.
    body: { reason: 'Water damage' },
  },
  {
    name: 'assets.customValues',
    call: () => assets().customValues(3),
    method: 'GET',
    url: '/api/assets/3/custom-values',
  },
  {
    name: 'assets.setCustomValues',
    call: () => assets().setCustomValues(3, { 'Cost centre': 'CC-11' }),
    method: 'PUT',
    url: '/api/assets/3/custom-values',
    // The map goes under `values` rather than being the body: a bare map would
    // collide with any field the request ever grows.
    body: { values: { 'Cost centre': 'CC-11' } },
  },
  {
    name: 'assets.assignQr',
    call: () => assets().assignQr(3),
    method: 'POST',
    url: '/api/assets/3/qr',
  },
  {
    name: 'assets.qrLabels',
    call: () => assets().qrLabels(),
    method: 'GET',
    url: '/api/assets/qr-labels',
  },
  {
    name: 'assets.categories',
    call: () => assets().categories(),
    method: 'GET',
    // It used to call /api/custom-fields and /api/categories at the root.
    url: '/api/assets/categories',
  },
  {
    name: 'assets.statuses',
    call: () => assets().statuses(),
    method: 'GET',
    url: '/api/assets/statuses',
  },

  /* --------------------------------------------------------- custom fields */

  {
    name: 'customFields.list',
    call: () => customFields().list(),
    method: 'GET',
    url: '/api/assets/custom-fields',
  },
  {
    name: 'customFields.create',
    call: () => customFields().create({ fieldName: 'Cost centre' } as never),
    method: 'POST',
    url: '/api/assets/custom-fields',
  },
  {
    name: 'customFields.retire',
    call: () => customFields().retire(7),
    method: 'POST',
    url: '/api/assets/custom-fields/7/retire',
  },
  {
    name: 'customFields.addOption',
    call: () => customFields().addOption(7, 'CC-11', 2),
    method: 'POST',
    url: '/api/assets/custom-fields/7/options',
    body: { optionValue: 'CC-11', displayOrder: 2 },
  },

  /* ----------------------------------------------------------- allocations */

  {
    name: 'allocations.list',
    call: () => allocations().list(),
    method: 'GET',
    url: '/api/allocations',
  },
  {
    name: 'allocations.mine',
    call: () => allocations().mine(),
    method: 'GET',
    url: '/api/allocations/mine',
  },
  {
    name: 'allocations.overdue',
    call: () => allocations().overdue(),
    method: 'GET',
    url: '/api/allocations/overdue',
  },
  {
    name: 'allocations.pending',
    call: () => allocations().pending(),
    method: 'GET',
    url: '/api/allocations/pending',
  },
  {
    name: 'allocations.request',
    call: () => allocations().request({ assetId: 3, employeeId: 9 } as never),
    method: 'POST',
    url: '/api/allocations/requests',
  },
  {
    name: 'allocations.approve',
    call: () => allocations().approve(11),
    method: 'POST',
    // Approve and reject take the same arguments and the same shape of route.
    url: '/api/allocations/requests/11/approve',
  },
  {
    name: 'allocations.reject',
    call: () => allocations().reject(11, { remarks: 'Not this quarter' } as never),
    method: 'POST',
    url: '/api/allocations/requests/11/reject',
    body: { remarks: 'Not this quarter' },
  },
  {
    name: 'allocations.requestReturn',
    call: () => allocations().requestReturn(21),
    method: 'POST',
    url: '/api/allocations/21/return-request',
  },
  {
    name: 'allocations.receiveReturn',
    call: () => allocations().receiveReturn(21),
    method: 'POST',
    url: '/api/allocations/21/receive-return',
  },

  /* ------------------------------------------------------ acknowledgements */

  {
    name: 'acknowledgements.list',
    call: () => acknowledgements().list(),
    method: 'GET',
    // It used to call /api/acks.
    url: '/api/allocations/acknowledgements',
  },
  {
    name: 'acknowledgements.generate',
    call: () => acknowledgements().generate(21),
    method: 'POST',
    url: '/api/allocations/21/acknowledgement',
  },
  {
    name: 'acknowledgements.sign',
    call: () => acknowledgements().sign(21, '/sig/21.png'),
    method: 'POST',
    url: '/api/allocations/21/acknowledgement/sign',
    body: { signatureImagePath: '/sig/21.png' },
  },
  {
    name: 'acknowledgements.approve',
    call: () => acknowledgements().approve(21),
    method: 'POST',
    url: '/api/allocations/21/acknowledgement/approve',
  },
  {
    name: 'acknowledgements.sites',
    call: () => acknowledgements().sites(),
    method: 'GET',
    url: '/api/allocations/customer-sites',
  },
  {
    name: 'acknowledgements.createSite',
    call: () => acknowledgements().createSite({ siteName: 'Fujitec Tower' } as never),
    method: 'POST',
    url: '/api/allocations/customer-sites',
  },
  {
    name: 'acknowledgements.mapAsset',
    call: () => acknowledgements().mapAsset(7, 3),
    method: 'POST',
    url: '/api/allocations/site-mappings',
    // Two bare numbers into one body. Transposed, this records the wrong
    // machine as installed at the wrong customer site.
    body: { customerSiteId: 7, assetId: 3 },
  },
  {
    name: 'acknowledgements.removeMapping',
    call: () => acknowledgements().removeMapping(31),
    method: 'POST',
    url: '/api/allocations/site-mappings/31/remove',
  },

  /* ---------------------------------------------------------- service desk */

  {
    name: 'serviceDesk.list(open only)',
    call: () => serviceDesk().list(true),
    method: 'GET',
    url: '/api/requests?openOnly=true',
  },
  {
    name: 'serviceDesk.list(everything)',
    call: () => serviceDesk().list(false),
    method: 'GET',
    // `false` is a filter value, not an absent one. Dropping it would quietly
    // serve the open-only list to a screen asking for the whole history.
    url: '/api/requests?openOnly=false',
  },
  {
    name: 'serviceDesk.history',
    call: () => serviceDesk().history(14),
    method: 'GET',
    url: '/api/requests/14/history',
  },
  {
    name: 'serviceDesk.categories',
    call: () => serviceDesk().categories(),
    method: 'GET',
    url: '/api/requests/categories',
  },
  {
    name: 'serviceDesk.create',
    call: () => serviceDesk().create({ subject: 'Laptop will not boot' } as never),
    method: 'POST',
    url: '/api/requests',
  },
  {
    name: 'serviceDesk.assign',
    call: () => serviceDesk().assign(14, 5),
    method: 'POST',
    url: '/api/requests/14/assign',
    body: { assignedToUserId: 5 },
  },
  // Each move is its own route because the server's rules differ per move. One
  // transition(status) endpoint would push that state machine onto the client.
  {
    name: 'serviceDesk.transition(start)',
    call: () => serviceDesk().transition(14, 'start', null),
    method: 'POST',
    url: '/api/requests/14/start',
    body: { notes: null },
  },
  {
    name: 'serviceDesk.transition(hold)',
    call: () => serviceDesk().transition(14, 'hold', 'Waiting on the vendor'),
    method: 'POST',
    url: '/api/requests/14/hold',
    body: { notes: 'Waiting on the vendor' },
  },
  {
    name: 'serviceDesk.transition(resolve)',
    call: () => serviceDesk().transition(14, 'resolve', 'Replaced the battery'),
    method: 'POST',
    url: '/api/requests/14/resolve',
    body: { notes: 'Replaced the battery' },
  },
  {
    name: 'serviceDesk.transition(close)',
    call: () => serviceDesk().transition(14, 'close', null),
    method: 'POST',
    url: '/api/requests/14/close',
    body: { notes: null },
  },
  {
    name: 'serviceDesk.transition(reject)',
    call: () => serviceDesk().transition(14, 'reject', 'Not an IT fault'),
    method: 'POST',
    url: '/api/requests/14/reject',
    body: { notes: 'Not an IT fault' },
  },
  {
    name: 'serviceDesk.transition(reopen)',
    call: () => serviceDesk().transition(14, 'reopen', 'Happened again'),
    method: 'POST',
    url: '/api/requests/14/reopen',
    body: { notes: 'Happened again' },
  },

  /* ------------------------------------------------------------- movements */

  {
    name: 'movements.list',
    call: () => movements().list(),
    method: 'GET',
    url: '/api/movements',
  },
  {
    name: 'movements.create',
    call: () => movements().create({ assetId: 3, toLocationId: 2 } as never),
    method: 'POST',
    url: '/api/movements',
  },
  {
    name: 'movements.receive',
    call: () => movements().receive(8),
    method: 'POST',
    url: '/api/movements/8/receive',
  },

  /* ------------------------------------------------------------- transfers */

  {
    name: 'transfers.list',
    call: () => transfers().list(),
    method: 'GET',
    url: '/api/transfers',
  },
  {
    name: 'transfers.create',
    call: () => transfers().create({ assetId: 3, transferType: 'Employee' } as never),
    method: 'POST',
    url: '/api/transfers',
  },
  {
    name: 'transfers.approve',
    call: () => transfers().approve(6),
    method: 'POST',
    url: '/api/transfers/6/approve',
  },
  {
    name: 'transfers.reject',
    call: () => transfers().reject(6, 'Wrong destination'),
    method: 'POST',
    url: '/api/transfers/6/reject',
    // The client's parameter is `reason`; the server's field is `remarks`. This
    // rename lives here, so here is the only place it can be checked.
    body: { remarks: 'Wrong destination' },
  },
  {
    name: 'transfers.complete',
    call: () => transfers().complete(6),
    method: 'POST',
    url: '/api/transfers/6/complete',
  },
  {
    name: 'transfers.cancel',
    call: () => transfers().cancel(6),
    method: 'POST',
    url: '/api/transfers/6/cancel',
  },

  /* ---------------------------------------------------------- verification */

  {
    name: 'verification.currentCycle',
    call: () => verification().currentCycle(),
    method: 'GET',
    // Singular is the open cycle, plural is every cycle. One letter apart, and
    // the singular one drives the whole verification screen.
    url: '/api/verification/cycle',
  },
  {
    name: 'verification.cycles',
    call: () => verification().cycles(),
    method: 'GET',
    url: '/api/verification/cycles',
  },
  {
    name: 'verification.createCycle',
    call: () => verification().createCycle({ cycleName: 'FY26 Q2' } as never),
    method: 'POST',
    url: '/api/verification/cycles',
  },
  {
    name: 'verification.closeCycle',
    call: () => verification().closeCycle(4),
    method: 'POST',
    url: '/api/verification/cycles/4/close',
  },
  {
    name: 'verification.rows',
    call: () => verification().rows(),
    method: 'GET',
    url: '/api/verification/assets',
  },
  {
    name: 'verification.record',
    call: () => verification().record({ assetId: 3, isFound: true } as never),
    method: 'POST',
    url: '/api/verification',
  },

  /* ------------------------------------------------------------- contracts */

  {
    name: 'contracts.list',
    call: () => contracts().list(),
    method: 'GET',
    url: '/api/contracts',
  },
  {
    name: 'contracts.get',
    call: () => contracts().get(12),
    method: 'GET',
    url: '/api/contracts/12',
  },
  {
    name: 'contracts.create',
    call: () => contracts().create({ contractNumber: 'AMC-1' } as never),
    method: 'POST',
    url: '/api/contracts',
  },
  {
    name: 'contracts.update',
    call: () => contracts().update(12, { contractNumber: 'AMC-1' } as never),
    method: 'PUT',
    url: '/api/contracts/12',
  },
  {
    name: 'contracts.delete',
    call: () => contracts().delete(12),
    method: 'DELETE',
    url: '/api/contracts/12',
  },
  {
    name: 'contracts.renew',
    call: () => contracts().renew(12, '2027-03-31'),
    method: 'POST',
    url: '/api/contracts/12/renew',
    // A bare date string, not an object — wrapping it would be rejected by a
    // server binding a plain value.
    body: '2027-03-31',
  },
  {
    name: 'contracts.linkAssets',
    call: () => contracts().linkAssets(12, [3, 4]),
    method: 'POST',
    url: '/api/contracts/12/assets',
    body: { assetIds: [3, 4] },
  },
  {
    name: 'contracts.unlinkAsset',
    call: () => contracts().unlinkAsset(12, 3),
    method: 'DELETE',
    url: '/api/contracts/12/assets/3',
  },

  /* ---------------------------------------------------------- organization */

  {
    name: 'organization.locations',
    call: () => organization().locations(),
    method: 'GET',
    url: '/api/organization/locations',
  },
  {
    name: 'organization.departments',
    call: () => organization().departments(),
    method: 'GET',
    url: '/api/organization/departments',
  },
  {
    name: 'organization.vendors',
    call: () => organization().vendors(),
    method: 'GET',
    url: '/api/organization/vendors',
  },
  {
    name: 'organization.employees',
    call: () => organization().employees(),
    method: 'GET',
    url: '/api/organization/employees',
  },
  {
    name: 'organization.applications',
    call: () => organization().applications(),
    method: 'GET',
    url: '/api/organization/applications',
  },
  {
    name: 'organization.addLocation',
    call: () => organization().addLocation('BLR', 'Bengaluru'),
    method: 'POST',
    url: '/api/organization/locations',
    // A branch added from the quick form is never the head office: there is
    // exactly one, and it is not created this way.
    body: { locationCode: 'BLR', locationName: 'Bengaluru', isHeadOffice: false },
  },
  {
    name: 'organization.addDepartment',
    call: () => organization().addDepartment('Finance'),
    method: 'POST',
    url: '/api/organization/departments',
    body: { departmentName: 'Finance' },
  },
  {
    name: 'organization.toggleDepartment',
    call: () => organization().toggleDepartment(3),
    method: 'POST',
    url: '/api/organization/departments/3/toggle',
  },
  {
    name: 'organization.updateLocation',
    call: () => organization().updateLocation(2, { locationName: 'Bengaluru' } as never),
    method: 'PUT',
    url: '/api/organization/locations/2',
  },
  {
    name: 'organization.addVendor',
    call: () => organization().addVendor({ vendorName: 'Redington' } as never),
    method: 'POST',
    url: '/api/organization/vendors',
  },
  {
    name: 'organization.updateVendor',
    call: () => organization().updateVendor(4, { vendorName: 'Redington' } as never),
    method: 'PUT',
    url: '/api/organization/vendors/4',
  },
  {
    name: 'organization.addEmployee',
    call: () => organization().addEmployee({ fullName: 'Asha Rao' } as never),
    method: 'POST',
    url: '/api/organization/employees',
  },
  {
    name: 'organization.updateEmployee',
    call: () => organization().updateEmployee(9, { fullName: 'Asha Rao' } as never),
    method: 'PUT',
    url: '/api/organization/employees/9',
  },
  {
    name: 'organization.deactivateEmployee',
    call: () => organization().deactivateEmployee(9),
    method: 'POST',
    url: '/api/organization/employees/9/deactivate',
  },
  {
    name: 'organization.addApplication',
    call: () => organization().addApplication('Tally'),
    method: 'POST',
    url: '/api/organization/applications',
    body: { applicationName: 'Tally' },
  },

  /* ------------------------------------------------------------ app access */

  {
    name: 'appAccess.grants',
    call: () => appAccess().grants(),
    method: 'GET',
    url: '/api/organization/app-access',
  },
  {
    name: 'appAccess.grant',
    call: () => appAccess().grant({ applicationId: 1, employeeId: 9 } as never),
    method: 'POST',
    url: '/api/organization/app-access',
  },
  {
    name: 'appAccess.revoke',
    call: () => appAccess().revoke(17),
    method: 'POST',
    url: '/api/organization/app-access/17/revoke',
  },

  /* --------------------------------------------------------- notifications */

  {
    name: 'notifications.list',
    call: () => notifications().list(),
    method: 'GET',
    url: '/api/notifications',
  },
  {
    name: 'notifications.markAllRead',
    call: () => notifications().markAllRead(),
    method: 'POST',
    url: '/api/notifications/mark-read',
  },

  /* --------------------------------------------------------------- reports */

  {
    name: 'dashboard.summary',
    call: () => dashboard().summary(),
    method: 'GET',
    // It used to call /api/dashboard/summary, which never existed.
    url: '/api/reports/dashboard',
  },
  {
    name: 'reports.ageing',
    call: () => reports().ageing(),
    method: 'GET',
    url: '/api/reports/ageing',
  },
  {
    name: 'reports.unmapped',
    call: () => reports().unmapped(),
    method: 'GET',
    url: '/api/reports/unmapped',
  },
  {
    name: 'reports.expiryDue',
    call: () => reports().expiryDue(30),
    method: 'GET',
    url: '/api/reports/expiry-due?withinDays=30',
  },
  {
    name: 'reports.pendingVerification',
    call: () => reports().pendingVerification(),
    method: 'GET',
    url: '/api/reports/pv-pending',
  },
  {
    name: 'reports.verificationCompletion',
    call: () => reports().verificationCompletion(),
    method: 'GET',
    url: '/api/reports/pv-completion',
  },
  {
    name: 'reports.activeAllocations',
    call: () => reports().activeAllocations(),
    method: 'GET',
    url: '/api/reports/active-allocations',
  },
  {
    name: 'reports.assetValue',
    call: () => reports().assetValue(),
    method: 'GET',
    url: '/api/reports/asset-value',
  },
  {
    name: 'reports.customFieldBreakdown',
    call: () => reports().customFieldBreakdown(7),
    method: 'GET',
    url: '/api/reports/custom-field/7',
  },
  {
    name: 'reports.idleAssets',
    call: () => reports().idleAssets(90),
    method: 'GET',
    url: '/api/reports/idle-assets?idleDays=90',
  },
  {
    name: 'reports.staleAgents',
    call: () => reports().staleAgents(),
    method: 'GET',
    url: '/api/reports/stale-agents',
  },
  {
    name: 'reports.healthAlerts',
    call: () => reports().healthAlerts(),
    method: 'GET',
    url: '/api/reports/health-alerts',
  },
  {
    name: 'reports.softwareCompliance',
    call: () => reports().softwareCompliance(),
    method: 'GET',
    url: '/api/reports/software-compliance',
  },

  /* ------------------------------------------------------------------- sap */

  {
    name: 'sap.logs',
    call: () => sap().logs(true),
    method: 'GET',
    url: '/api/sap/logs?failedOnly=true',
  },
  {
    name: 'sap.summary',
    call: () => sap().summary(),
    method: 'GET',
    url: '/api/sap/summary',
  },
  {
    name: 'sap.pull',
    call: () => sap().pull(),
    method: 'POST',
    // Pull brings SAP's master data in; drain pushes queued transfers out. Same
    // shape, opposite direction, and no argument to tell them apart.
    url: '/api/sap/pull',
  },
  {
    name: 'sap.drain',
    call: () => sap().drain(),
    method: 'POST',
    url: '/api/sap/drain',
  },
  {
    name: 'sap.retry',
    call: () => sap().retry(88),
    method: 'POST',
    url: '/api/sap/logs/88/retry',
  },

  /* --------------------------------------------------------------- devices */

  {
    name: 'devices.health',
    call: () => devices().health(),
    method: 'GET',
    // It used to call /api/devices/health.
    url: '/api/devices',
  },
  {
    name: 'devices.discovered',
    call: () => devices().discovered(true),
    method: 'GET',
    url: '/api/devices/discovered?pendingOnly=true',
  },
  {
    name: 'devices.link',
    call: () => devices().link(41, 3),
    method: 'POST',
    url: '/api/devices/discovered/41/link',
    body: { assetId: 3 },
  },
  {
    name: 'devices.register',
    call: () =>
      devices().register(41, { assetNumber: 'LAP-0184', assetCategoryId: 4, locationId: 2 }),
    method: 'POST',
    url: '/api/devices/discovered/41/register',
  },
  {
    name: 'devices.ignore',
    call: () => devices().ignore(41),
    method: 'POST',
    url: '/api/devices/discovered/41/ignore',
  },
  {
    name: 'devices.issueKey',
    call: () => devices().issueKey('Bengaluru agents'),
    method: 'POST',
    url: '/api/devices/keys',
    body: 'Bengaluru agents',
  },
  {
    name: 'devices.revokeKey',
    call: () => devices().revokeKey(2),
    method: 'POST',
    url: '/api/devices/keys/2/revoke',
  },

  /* ------------------------------------------------------ software catalog */

  {
    name: 'softwareCatalog.list',
    call: () => softwareCatalog().list(false),
    method: 'GET',
    url: '/api/software-catalog?includeInactive=false',
  },
  {
    name: 'softwareCatalog.create',
    call: () => softwareCatalog().create({ softwareName: 'Office' } as never),
    method: 'POST',
    url: '/api/software-catalog',
  },
  {
    name: 'softwareCatalog.update',
    call: () => softwareCatalog().update(5, { softwareName: 'Office' } as never),
    method: 'PUT',
    url: '/api/software-catalog/5',
  },
  {
    name: 'softwareCatalog.deactivate',
    call: () => softwareCatalog().deactivate(5),
    method: 'DELETE',
    url: '/api/software-catalog/5',
  },

  /* -------------------------------------------------------------- settings */

  {
    name: 'settings.emailProfiles',
    call: () => settings().emailProfiles(),
    method: 'GET',
    // It used to call /api/email-settings.
    url: '/api/settings/email',
  },
  {
    name: 'settings.createEmailProfile',
    call: () => settings().createEmailProfile({ profileName: 'Primary' } as never),
    method: 'POST',
    url: '/api/settings/email',
  },
  {
    name: 'settings.updateEmailProfile',
    call: () => settings().updateEmailProfile(1, { profileName: 'Primary' } as never),
    method: 'PUT',
    url: '/api/settings/email/1',
  },
  {
    name: 'settings.setDefaultEmailProfile',
    call: () => settings().setDefaultEmailProfile(1),
    method: 'POST',
    url: '/api/settings/email/1/default',
  },
  {
    name: 'settings.sendTestEmail',
    call: () => settings().sendTestEmail(1, 'asha@example.com'),
    method: 'POST',
    url: '/api/settings/email/1/test',
    body: { toAddress: 'asha@example.com' },
  },
];

describe('API clients', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideAmsApi()],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  for (const testCase of CASES) {
    it(`${testCase.name} hits ${testCase.method} ${testCase.url}`, () => {
      testCase.call().subscribe({ error: () => undefined });

      const request = http.expectOne(testCase.url);

      expect(request.request.method).toBe(testCase.method);

      if ('body' in testCase) {
        expect(request.request.body).toEqual(testCase.body);
      }

      request.flush(null);
    });
  }

  it('EveryRouteIsRelative', () => {
    // The dev proxy forwards `/api/`, production serves it same-origin, and the
    // bearer interceptor keys off exactly that prefix. An absolute URL would
    // quietly opt out of all three.
    for (const testCase of CASES) {
      expect(testCase.url.startsWith('/api/')).toBe(true);
    }
  });

  it('EveryRouteAppearsOnceSoNoRowSilentlyShadowsAnother', () => {
    const seen = new Set(CASES.map((testCase) => `${testCase.method} ${testCase.url}`));

    // A duplicated row is a method that never got its own case — the table
    // looks complete while one client method goes unexercised.
    expect(seen.size).toBe(CASES.length);
  });

  it('UnreadCount_UnwrapsTheEnvelope', () => {
    let count: number | null = null;

    notifications()
      .unreadCount()
      .subscribe((value) => (count = value));

    http.expectOne('/api/notifications/unread-count').flush({ count: 6 });

    // The server wraps it in an object so the shape can grow; the badge wants a
    // number, and unwrapping it once here beats every caller reaching in.
    expect(count).toBe(6);
  });

  it('UnreadCount_WithNothingInTheEnvelope_ReadsZero', () => {
    let count: number | null = null;

    notifications()
      .unreadCount()
      .subscribe((value) => (count = value));

    http.expectOne('/api/notifications/unread-count').flush({});

    // A missing count is none, not unknown — a badge rendering NaN is worse
    // than a badge rendering nothing.
    expect(count).toBe(0);
  });

  it('NavBadges_TakesEachNumberFromTheModuleThatOwnsIt', () => {
    let badges: Record<string, number> | null = null;

    dashboard()
      .navBadges()
      .subscribe((value) => (badges = value as unknown as Record<string, number>));

    // There is no single badge endpoint by design: the numbers come from three
    // modules, and one route serving them all would have to know about each.
    http.expectOne('/api/reports/dashboard').flush({
      openRequests: 3,
      pendingApprovals: 2,
      contractsExpiringSoon: 1,
      staleAgents: 5,
      unregisteredDevices: 7,
    });
    http.expectOne('/api/notifications/unread-count').flush({ count: 9 });
    http.expectOne('/api/sap/summary').flush({ failedCount: 4 });

    // Each of these is a number somebody acts on. A badge wired to a
    // neighbouring counter sends people to a screen with nothing waiting on it,
    // which is how a badge stops being read at all.
    expect(badges).toEqual({
      unreadNotifications: 9,
      pendingAllocations: 2,
      openTickets: 3,
      expiringContracts: 1,
      deviceAlerts: 5,
      unregisteredDevices: 7,
      failedSapSyncs: 4,
    });
  });

  it('NavBadges_WithEveryCounterMissing_ReadsZeroRatherThanBlank', () => {
    let badges: Record<string, number> | null = null;

    dashboard()
      .navBadges()
      .subscribe((value) => (badges = value as unknown as Record<string, number>));

    http.expectOne('/api/reports/dashboard').flush({});
    http.expectOne('/api/notifications/unread-count').flush({});
    http.expectOne('/api/sap/summary').flush({});

    expect(Object.values(badges ?? {})).toEqual([0, 0, 0, 0, 0, 0, 0]);
  });

  it('Verification_UploadPhoto_PostsMultipartUnderTheFieldTheServerBinds', () => {
    const photo = new File(['x'], 'asset-3.jpg', { type: 'image/jpeg' });

    verification().uploadPhoto(photo).subscribe({ error: () => undefined });

    const request = http.expectOne('/api/verification/photo');
    const body = request.request.body as FormData;

    // The one call that does not go through TypedHttp: a multipart upload has
    // no JSON body to type. The field name is what the server binds on, and
    // nothing checks it at compile time.
    expect(body).toBeInstanceOf(FormData);
    expect((body.get('photo') as File).name).toBe('asset-3.jpg');

    request.flush({ storedPath: '/photos/asset-3.jpg' });
  });
});
