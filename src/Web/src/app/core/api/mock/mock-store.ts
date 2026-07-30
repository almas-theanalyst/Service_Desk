import { Injectable, signal } from '@angular/core';

import type {
  AcknowledgementStatus,
  AssetEventItem,
  CustomFieldType,
  VerificationCondition,
} from '../models';

/**
 * The in-memory database behind the mock clients.
 *
 * It exists because the AMS schema has no migration applied yet: without it the
 * client could be compiled but never seen, and a UI nobody has operated is a UI
 * nobody has reviewed. The seed is the design prototype's own dataset — twelve
 * assets, six employees, four locations, the tickets, contracts, movements,
 * transfers, grants, sync log and agent fleet — so screenshots of this app and
 * of the design compare row for row.
 *
 * Two rules are enforced here rather than left to callers, because they are the
 * two the real system enforces in a transaction and a mock that diverges on
 * them teaches the wrong shape:
 *
 *   1. `patchAsset` appends an `AssetEvent` in the same call that moves the
 *      asset. There is no way to move an asset without a timeline entry, which
 *      is exactly `IAssetStateWrites`.
 *   2. Allocation approval refuses a second active allocation for one asset —
 *      the client-side reading of `UX_AssetAllocation_OneActivePerAsset`.
 *
 * Everything is held in signals so a mutation from a dialog is visible to every
 * screen reading it without a refetch.
 */

export interface MockAsset {
  id: number;
  assetNumber: string;
  assetName: string;
  categoryName: string;
  locationId: number;
  statusName: string;
  serialNumber: string;
  holderEmployeeId: number | null;
  purchaseCost: number;
  events: AssetEventItem[];
}

export interface MockAllocation {
  id: number;
  assetId: number;
  employeeId: number;
  allocatedOnUtc: string;
  expectedReturnDate: string | null;
  status: 'Pending' | 'Active' | 'ReturnRequested' | 'Returned' | 'Rejected';
}

export interface MockTicket {
  id: number;
  requestNumber: string;
  kind: string;
  subject: string;
  priority: string;
  requesterEmployeeId: number | null;
  requesterName: string;
  assigneeName: string | null;
  status: string;
  createdOnUtc: string;
  history: { occurredOnUtc: string; entryText: string; performedBy: string }[];
}

export interface MockMovement {
  id: number;
  assetId: number;
  movementType: string;
  fromLocationId: number;
  toLocationId: number;
  courier: string;
  trackingNumber: string;
  status: 'InTransit' | 'Received' | 'Cancelled';
  shippedOnUtc: string;
}

export interface MockTransfer {
  id: number;
  assetId: number;
  transferType: string;
  from: string;
  to: string;
  toLocationId: number | null;
  toEmployeeId: number | null;
  status: 'Requested' | 'Approved' | 'Rejected' | 'Completed';
  requestedOnUtc: string;
}

export interface MockContract {
  id: number;
  contractNumber: string;
  contractName: string;
  contractType: string;
  vendorId: number | null;
  startDate: string;
  endDate: string;
  contractValue: number | null;
  coveredAssetCount: number;
  autoRenew: boolean;
  renewalCount: number;
}

export interface MockEmployee {
  id: number;
  employeeCode: string;
  fullName: string;
  departmentId: number;
  locationId: number;
  reportingManagerName: string;
}

export interface MockLocation {
  id: number;
  locationCode: string;
  locationName: string;
  isHeadOffice: boolean;
  isActive: boolean;
}

export interface MockDepartment {
  id: number;
  departmentName: string;
  isActive: boolean;
}

export interface MockVendor {
  id: number;
  vendorName: string;
  contactPerson: string;
  phone: string;
}

export interface MockCustomField {
  id: number;
  categoryName: string;
  fieldName: string;
  fieldType: CustomFieldType;
  isRequired: boolean;
  isActive: boolean;
}

export interface MockGrant {
  id: number;
  employeeId: number;
  applicationId: number;
  appLogin: string;
  grantedOn: string;
  revokedOn: string | null;
}

export interface MockNotification {
  id: number;
  text: string;
  createdOnUtc: string;
  isRead: boolean;
  link: string | null;
}

export interface MockAcknowledgement {
  id: number;
  allocationId: number;
  assetLabel: string;
  employeeName: string;
  status: AcknowledgementStatus;
}

export interface MockSite {
  id: number;
  siteName: string;
  city: string;
  mappedAssetCount: number;
}

export interface MockDevice {
  id: number;
  assetId: number | null;
  hostName: string;
  cpuPercent: number;
  memoryPercent: number;
  diskPercent: number;
  lastSeenLabel: string;
  isStale: boolean;
}

export interface MockDiscovered {
  id: number;
  hostName: string;
  serialNumber: string;
  operatingSystem: string;
  status: 'Pending' | 'Linked' | 'Registered' | 'Ignored';
}

export interface MockSapLog {
  id: number;
  occurredOnUtc: string;
  direction: 'Inbound' | 'Outbound';
  syncType: string;
  status: 'Success' | 'Failed';
  message: string;
}

export interface MockSmtpProfile {
  id: number;
  profileName: string;
  host: string;
  fromAddress: string;
  isDefault: boolean;
}

export interface MockVerification {
  assetId: number;
  condition: VerificationCondition;
  verifiedBy: string;
}

/** Every asset category the seed uses; drives the custom-field tabs too. */
export const ASSET_CATEGORIES = [
  'Laptop',
  'Desktop',
  'Monitor',
  'Printer',
  'Server',
  'Network',
] as const;

export const ASSET_STATUSES = ['In Stock', 'Allocated', 'Under Repair', 'Scrapped'] as const;

const DAY = 86_400_000;

/** Days before or after now, as an ISO instant — keeps the seed relative. */
function at(days: number, hour = 9): string {
  const when = new Date(Date.now() + days * DAY);
  when.setHours(hour, 0, 0, 0);
  return when.toISOString();
}

/** Days from now as a plain date, for the DateOnly columns. */
function on(days: number): string {
  return new Date(Date.now() + days * DAY).toISOString().slice(0, 10);
}

@Injectable({ providedIn: 'root' })
export class MockStore {
  readonly locations = signal<MockLocation[]>([
    { id: 1, locationCode: 'LOC-01', locationName: 'Head Office', isHeadOffice: true, isActive: true },
    { id: 2, locationCode: 'LOC-02', locationName: 'Chennai Branch', isHeadOffice: false, isActive: true },
    { id: 3, locationCode: 'LOC-03', locationName: 'Pune Branch', isHeadOffice: false, isActive: true },
    { id: 4, locationCode: 'LOC-04', locationName: 'Delhi Branch', isHeadOffice: false, isActive: true },
  ]);

  readonly departments = signal<MockDepartment[]>([
    { id: 1, departmentName: 'Information Technology', isActive: true },
    { id: 2, departmentName: 'Finance', isActive: true },
    { id: 3, departmentName: 'Human Resources', isActive: true },
    { id: 4, departmentName: 'Operations', isActive: true },
    { id: 5, departmentName: 'Admin', isActive: false },
  ]);

  readonly vendors = signal<MockVendor[]>([
    { id: 1, vendorName: 'Dell India', contactPerson: 'Ravi Menon', phone: '+91 98400 11223' },
    { id: 2, vendorName: 'HP Enterprise', contactPerson: 'Sunita Rao', phone: '+91 98111 44556' },
    { id: 3, vendorName: 'Redington', contactPerson: 'Imran Khan', phone: '+91 99620 77889' },
    { id: 4, vendorName: 'Microsoft', contactPerson: 'Partner Desk', phone: '1800 111 100' },
  ]);

  readonly employees = signal<MockEmployee[]>([
    { id: 1, employeeCode: 'EMP-0141', fullName: 'Arun Prakash', departmentId: 1, locationId: 1, reportingManagerName: 'Vikram Singh' },
    { id: 2, employeeCode: 'EMP-0177', fullName: 'Meera Iyer', departmentId: 2, locationId: 2, reportingManagerName: 'Anita Desai' },
    { id: 3, employeeCode: 'EMP-0189', fullName: 'Sanjay Kulkarni', departmentId: 4, locationId: 2, reportingManagerName: 'Anita Desai' },
    { id: 4, employeeCode: 'EMP-0204', fullName: 'Divya Nair', departmentId: 1, locationId: 4, reportingManagerName: 'Vikram Singh' },
    { id: 5, employeeCode: 'EMP-0218', fullName: 'Rahul Verma', departmentId: 5, locationId: 3, reportingManagerName: 'Anita Desai' },
    { id: 6, employeeCode: 'EMP-0223', fullName: 'Kavitha Raman', departmentId: 2, locationId: 1, reportingManagerName: 'Vikram Singh' },
  ]);

  readonly assets = signal<MockAsset[]>([
    {
      id: 1, assetNumber: 'AST-1001', assetName: 'Dell Latitude 5440', categoryName: 'Laptop', locationId: 1,
      statusName: 'Allocated', serialNumber: 'DL5440-8812', holderEmployeeId: 1, purchaseCost: 85_000,
      events: [
        { occurredOnUtc: at(-199), eventType: 'Created', description: 'Asset registered' },
        { occurredOnUtc: at(-191), eventType: 'Allocated', description: 'Allocated to Arun Prakash' },
        { occurredOnUtc: at(-150), eventType: 'PhysicallyVerified', description: 'Physically verified (FY25)' },
      ],
    },
    {
      id: 2, assetNumber: 'AST-1002', assetName: 'HP EliteBook 840 G9', categoryName: 'Laptop', locationId: 2,
      statusName: 'Allocated', serialNumber: 'HP840-3341', holderEmployeeId: 2, purchaseCost: 92_000,
      events: [
        { occurredOnUtc: at(-177), eventType: 'Created', description: 'Asset registered' },
        { occurredOnUtc: at(-170), eventType: 'Allocated', description: 'Allocated to Meera Iyer' },
      ],
    },
    {
      id: 3, assetNumber: 'AST-1003', assetName: 'Dell UltraSharp U2723QE', categoryName: 'Monitor', locationId: 1,
      statusName: 'In Stock', serialNumber: 'DU27-5520', holderEmployeeId: null, purchaseCost: 42_000,
      events: [{ occurredOnUtc: at(-165), eventType: 'Created', description: 'Asset registered' }],
    },
    {
      id: 4, assetNumber: 'AST-1004', assetName: 'Lenovo ThinkCentre M70q', categoryName: 'Desktop', locationId: 3,
      statusName: 'In Stock', serialNumber: 'LTC-7789', holderEmployeeId: null, purchaseCost: 55_000,
      events: [
        { occurredOnUtc: at(-151), eventType: 'Created', description: 'Asset registered' },
        { occurredOnUtc: at(-134), eventType: 'Received', description: 'Transferred to Pune Branch' },
      ],
    },
    {
      id: 5, assetNumber: 'AST-1005', assetName: 'HP LaserJet Pro M428', categoryName: 'Printer', locationId: 2,
      statusName: 'Under Repair', serialNumber: 'HPLJ-1204', holderEmployeeId: null, purchaseCost: 38_000,
      events: [
        { occurredOnUtc: at(-206), eventType: 'Created', description: 'Asset registered' },
        { occurredOnUtc: at(-28), eventType: 'ServiceRequestRaised', description: 'Ticket TKT-2026-000119 raised' },
        { occurredOnUtc: at(-27), eventType: 'StatusChanged', description: 'Status changed to Under Repair' },
      ],
    },
    {
      id: 6, assetNumber: 'AST-1006', assetName: 'Dell PowerEdge R650', categoryName: 'Server', locationId: 1,
      statusName: 'In Stock', serialNumber: 'PE650-0091', holderEmployeeId: null, purchaseCost: 480_000,
      events: [{ occurredOnUtc: at(-99), eventType: 'Created', description: 'Asset registered' }],
    },
    {
      id: 7, assetNumber: 'AST-1007', assetName: 'MacBook Pro 14 M3', categoryName: 'Laptop', locationId: 4,
      statusName: 'Allocated', serialNumber: 'MBP14-6672', holderEmployeeId: 4, purchaseCost: 189_000,
      events: [
        { occurredOnUtc: at(-85), eventType: 'Created', description: 'Asset registered' },
        { occurredOnUtc: at(-79), eventType: 'Allocated', description: 'Allocated to Divya Nair' },
      ],
    },
    {
      id: 8, assetNumber: 'AST-1008', assetName: 'Cisco Catalyst 9200', categoryName: 'Network', locationId: 1,
      statusName: 'In Stock', serialNumber: 'CC92-4410', holderEmployeeId: null, purchaseCost: 210_000,
      events: [{ occurredOnUtc: at(-58), eventType: 'Created', description: 'Asset registered' }],
    },
    {
      id: 9, assetNumber: 'AST-1009', assetName: 'Lenovo ThinkPad T14s', categoryName: 'Laptop', locationId: 1,
      statusName: 'Allocated', serialNumber: 'LT14-9034', holderEmployeeId: 6, purchaseCost: 98_000,
      events: [
        { occurredOnUtc: at(-50), eventType: 'Created', description: 'Asset registered' },
        { occurredOnUtc: at(-45), eventType: 'Allocated', description: 'Allocated to Kavitha Raman' },
      ],
    },
    {
      id: 10, assetNumber: 'AST-1010', assetName: 'Samsung ViewFinity S8', categoryName: 'Monitor', locationId: 4,
      statusName: 'In Stock', serialNumber: 'SVF-2208', holderEmployeeId: null, purchaseCost: 36_000,
      events: [{ occurredOnUtc: at(-29), eventType: 'Created', description: 'Asset registered' }],
    },
    {
      id: 11, assetNumber: 'AST-1011', assetName: 'HP ProBook 450 G10', categoryName: 'Laptop', locationId: 1,
      statusName: 'Scrapped', serialNumber: 'HPB450-118', holderEmployeeId: null, purchaseCost: 61_000,
      events: [
        { occurredOnUtc: at(-1_600), eventType: 'Created', description: 'Asset registered' },
        { occurredOnUtc: at(-122), eventType: 'PhysicallyVerified', description: 'PV condition: Scrap' },
        { occurredOnUtc: at(-117), eventType: 'Scrapped', description: 'Scrapped' },
      ],
    },
    {
      id: 12, assetNumber: 'AST-1012', assetName: 'Epson EB-X51 Projector', categoryName: 'Monitor', locationId: 3,
      statusName: 'In Stock', serialNumber: 'EPX51-773', holderEmployeeId: null, purchaseCost: 45_000,
      events: [{ occurredOnUtc: at(-19), eventType: 'Created', description: 'Asset registered' }],
    },
  ]);

  readonly allocations = signal<MockAllocation[]>([
    { id: 41, assetId: 1, employeeId: 1, allocatedOnUtc: at(-191), expectedReturnDate: null, status: 'Active' },
    { id: 42, assetId: 2, employeeId: 2, allocatedOnUtc: at(-170), expectedReturnDate: null, status: 'Active' },
    { id: 43, assetId: 7, employeeId: 4, allocatedOnUtc: at(-79), expectedReturnDate: null, status: 'Active' },
    { id: 44, assetId: 9, employeeId: 6, allocatedOnUtc: at(-45), expectedReturnDate: on(14), status: 'ReturnRequested' },
    { id: 45, assetId: 3, employeeId: 5, allocatedOnUtc: at(-2), expectedReturnDate: null, status: 'Pending' },
  ]);

  readonly tickets = signal<MockTicket[]>([
    {
      id: 119, requestNumber: 'TKT-2026-000119', kind: 'AssetIssue', subject: 'Printer jamming every 10 pages',
      priority: 'High', requesterEmployeeId: 2, requesterName: 'Meera Iyer', assigneeName: 'Suresh Kumar',
      status: 'InProgress', createdOnUtc: at(-28),
      history: [
        { occurredOnUtc: at(-28), entryText: 'Created', performedBy: 'Meera Iyer' },
        { occurredOnUtc: at(-28, 14), entryText: 'Assigned to Suresh Kumar', performedBy: 'Anita Desai' },
        { occurredOnUtc: at(-27), entryText: 'Status changed to InProgress; asset moved to Under Repair', performedBy: 'Suresh Kumar' },
      ],
    },
    {
      id: 124, requestNumber: 'TKT-2026-000124', kind: 'SupportTicket', subject: 'VPN disconnects on Chennai Wi-Fi',
      priority: 'Medium', requesterEmployeeId: 3, requesterName: 'Sanjay Kulkarni', assigneeName: null,
      status: 'Open', createdOnUtc: at(-6),
      history: [{ occurredOnUtc: at(-6), entryText: 'Created', performedBy: 'Sanjay Kulkarni' }],
    },
    {
      id: 125, requestNumber: 'TKT-2026-000125', kind: 'NewService', subject: 'New joiner setup — 2 laptops + email',
      priority: 'Medium', requesterEmployeeId: null, requesterName: 'HR (on behalf)', assigneeName: 'Priya Nandakumar',
      status: 'Assigned', createdOnUtc: at(-4),
      history: [
        { occurredOnUtc: at(-4), entryText: 'Created on behalf of new joiners', performedBy: 'HR' },
        { occurredOnUtc: at(-3), entryText: 'Assigned to Priya Nandakumar', performedBy: 'Vikram Singh' },
      ],
    },
    {
      id: 126, requestNumber: 'TKT-2026-000126', kind: 'SupportTicket', subject: 'Outlook mailbox full — archive request',
      priority: 'Low', requesterEmployeeId: 4, requesterName: 'Divya Nair', assigneeName: 'Suresh Kumar',
      status: 'Resolved', createdOnUtc: at(-3),
      history: [
        { occurredOnUtc: at(-3), entryText: 'Created', performedBy: 'Divya Nair' },
        { occurredOnUtc: at(-2), entryText: 'Resolved: online archive enabled', performedBy: 'Suresh Kumar' },
      ],
    },
  ]);

  readonly movements = signal<MockMovement[]>([
    { id: 1, assetId: 4, movementType: 'Transfer', fromLocationId: 1, toLocationId: 3, courier: 'BlueDart', trackingNumber: 'BD99812', status: 'Received', shippedOnUtc: at(-136) },
    { id: 2, assetId: 12, movementType: 'Transfer', fromLocationId: 1, toLocationId: 3, courier: 'DTDC', trackingNumber: 'DT44720', status: 'InTransit', shippedOnUtc: at(-4) },
    { id: 3, assetId: 10, movementType: 'Transfer', fromLocationId: 2, toLocationId: 4, courier: 'BlueDart', trackingNumber: 'BD99904', status: 'InTransit', shippedOnUtc: at(-2) },
  ]);

  readonly transfers = signal<MockTransfer[]>([
    { id: 18, assetId: 9, transferType: 'Employee', from: 'Kavitha Raman', to: 'Rahul Verma', toLocationId: null, toEmployeeId: 5, status: 'Requested', requestedOnUtc: at(-3) },
    { id: 19, assetId: 8, transferType: 'Branch', from: 'Head Office', to: 'Chennai Branch', toLocationId: 2, toEmployeeId: null, status: 'Approved', requestedOnUtc: at(-9) },
    { id: 20, assetId: 5, transferType: 'CostCenter', from: 'CC-IT-01', to: 'CC-ADM-02', toLocationId: null, toEmployeeId: null, status: 'Completed', requestedOnUtc: at(-20) },
  ]);

  readonly contracts = signal<MockContract[]>([
    { id: 1, contractNumber: 'CON-2024-08', contractName: 'Laptop AMC — Dell fleet', contractType: 'AMC', vendorId: 1, startDate: on(-700), endDate: on(32), contractValue: 450_000, coveredAssetCount: 5, autoRenew: true, renewalCount: 1 },
    { id: 2, contractNumber: 'CON-2025-02', contractName: 'Microsoft 365 E3 licences', contractType: 'License', vendorId: 4, startDate: on(-500), endDate: on(138), contractValue: 1_240_000, coveredAssetCount: 0, autoRenew: true, renewalCount: 2 },
    { id: 3, contractNumber: 'CON-2024-11', contractName: 'Server support — PowerEdge', contractType: 'Support', vendorId: 1, startDate: on(-720), endDate: on(13), contractValue: 320_000, coveredAssetCount: 1, autoRenew: false, renewalCount: 0 },
    { id: 4, contractNumber: 'CON-2025-06', contractName: 'Printer lease — LaserJet', contractType: 'Lease', vendorId: 2, startDate: on(-400), endDate: on(305), contractValue: 96_000, coveredAssetCount: 1, autoRenew: false, renewalCount: 0 },
  ]);

  readonly verifications = signal<MockVerification[]>([
    { assetId: 1, condition: 'Good', verifiedBy: 'Suresh Kumar' },
    { assetId: 2, condition: 'Good', verifiedBy: 'Suresh Kumar' },
    { assetId: 5, condition: 'Repair', verifiedBy: 'Priya Nandakumar' },
  ]);

  readonly customFields = signal<MockCustomField[]>([
    { id: 1, categoryName: 'Laptop', fieldName: 'Battery health %', fieldType: 'Percentage', isRequired: false, isActive: true },
    { id: 2, categoryName: 'Laptop', fieldName: 'Charger serial', fieldType: 'Text', isRequired: true, isActive: true },
    { id: 3, categoryName: 'Laptop', fieldName: 'TPM enabled', fieldType: 'Boolean', isRequired: false, isActive: true },
    { id: 4, categoryName: 'Server', fieldName: 'Rack position', fieldType: 'Text', isRequired: true, isActive: true },
    { id: 5, categoryName: 'Server', fieldName: 'iLO / iDRAC IP', fieldType: 'Text', isRequired: true, isActive: true },
    { id: 6, categoryName: 'Printer', fieldName: 'Page counter', fieldType: 'Number', isRequired: false, isActive: true },
    { id: 7, categoryName: 'Monitor', fieldName: 'Panel size (in)', fieldType: 'Number', isRequired: false, isActive: true },
  ]);

  readonly applications = signal<{ id: number; applicationName: string }[]>([
    { id: 1, applicationName: 'ERP' },
    { id: 2, applicationName: 'DMS' },
    { id: 3, applicationName: 'Email' },
    { id: 4, applicationName: 'VPN' },
    { id: 5, applicationName: 'SAP GUI' },
  ]);

  readonly grants = signal<MockGrant[]>([
    { id: 1, employeeId: 1, applicationId: 1, appLogin: 'arun.p', grantedOn: on(-189), revokedOn: null },
    { id: 2, employeeId: 1, applicationId: 4, appLogin: 'arun.p', grantedOn: on(-189), revokedOn: null },
    { id: 3, employeeId: 2, applicationId: 1, appLogin: 'meera.i', grantedOn: on(-169), revokedOn: null },
    { id: 4, employeeId: 2, applicationId: 2, appLogin: 'meera.i', grantedOn: on(-169), revokedOn: on(-30) },
    { id: 5, employeeId: 4, applicationId: 5, appLogin: 'divya.n', grantedOn: on(-77), revokedOn: null },
    { id: 6, employeeId: 6, applicationId: 3, appLogin: 'kavitha.r', grantedOn: on(-44), revokedOn: null },
  ]);

  readonly notifications = signal<MockNotification[]>([
    { id: 1, text: 'Contract CON-2024-11 (Server support) expires in 13 days', createdOnUtc: at(0, 7), isRead: false, link: '/contracts' },
    { id: 2, text: 'Kavitha Raman requested return of AST-1009', createdOnUtc: at(-1), isRead: false, link: '/allocations' },
    { id: 3, text: 'Allocation request: Dell UltraSharp → Rahul Verma awaiting approval', createdOnUtc: at(-2), isRead: false, link: '/allocations' },
    { id: 4, text: 'Agent: AST-1002 low disk space (C: 6% free)', createdOnUtc: at(-3), isRead: true, link: '/devices' },
    { id: 5, text: 'PV cycle FY26 started — 12 assets in scope', createdOnUtc: at(-5), isRead: true, link: '/verification' },
  ]);

  readonly acknowledgements = signal<MockAcknowledgement[]>([
    { id: 1, allocationId: 41, assetLabel: 'AST-1001 · Dell Latitude 5440', employeeName: 'Arun Prakash', status: 'Completed' },
    { id: 2, allocationId: 43, assetLabel: 'AST-1007 · MacBook Pro 14 M3', employeeName: 'Divya Nair', status: 'PendingManagerApproval' },
    { id: 3, allocationId: 44, assetLabel: 'AST-1009 · Lenovo ThinkPad T14s', employeeName: 'Kavitha Raman', status: 'PendingSignature' },
    { id: 4, allocationId: 42, assetLabel: 'AST-1002 · HP EliteBook 840 G9', employeeName: 'Meera Iyer', status: 'NotGenerated' },
  ]);

  readonly sites = signal<MockSite[]>([
    { id: 1, siteName: 'Prestige Tech Park — Tower B', city: 'Bengaluru', mappedAssetCount: 2 },
    { id: 2, siteName: 'Phoenix Mall Elevators', city: 'Chennai', mappedAssetCount: 1 },
    { id: 3, siteName: 'Metro Depot Site 4', city: 'Delhi', mappedAssetCount: 0 },
  ]);

  readonly devices = signal<MockDevice[]>([
    { id: 1, assetId: 1, hostName: 'LT-ARUN-01', cpuPercent: 34, memoryPercent: 62, diskPercent: 41, lastSeenLabel: '2 min ago', isStale: false },
    { id: 2, assetId: 2, hostName: 'LT-MEERA-02', cpuPercent: 22, memoryPercent: 88, diskPercent: 94, lastSeenLabel: '4 min ago', isStale: false },
    { id: 3, assetId: 7, hostName: 'MBP-DIVYA', cpuPercent: 12, memoryPercent: 47, diskPercent: 58, lastSeenLabel: '1 min ago', isStale: false },
    { id: 4, assetId: 9, hostName: 'LT-KAVITHA', cpuPercent: 0, memoryPercent: 0, diskPercent: 66, lastSeenLabel: '9 days ago', isStale: true },
  ]);

  readonly discovered = signal<MockDiscovered[]>([
    { id: 1, hostName: 'DT-UNKNOWN-17', serialNumber: 'MXL2340PQR', operatingSystem: 'Windows 11 Pro', status: 'Pending' },
    { id: 2, hostName: 'LT-GUEST-03', serialNumber: '5CD1189XYZ', operatingSystem: 'Windows 10 Pro', status: 'Pending' },
  ]);

  readonly sapLogs = signal<MockSapLog[]>([
    { id: 1, occurredOnUtc: at(0, 6), direction: 'Inbound', syncType: 'Asset master pull', status: 'Success', message: '214 assets upserted, 0 conflicts' },
    { id: 2, occurredOnUtc: at(0, 6), direction: 'Outbound', syncType: 'Assignment update', status: 'Success', message: 'AST-1007 → Divya Nair pushed' },
    { id: 3, occurredOnUtc: at(-1, 18), direction: 'Outbound', syncType: 'Transfer sync', status: 'Failed', message: 'TR-19: SAP cost centre CC-CHN-02 not found' },
    { id: 4, occurredOnUtc: at(-1, 6), direction: 'Inbound', syncType: 'Asset master pull', status: 'Success', message: '214 assets, 2 new from SAP' },
    { id: 5, occurredOnUtc: at(-3, 21), direction: 'Outbound', syncType: 'PV status batch', status: 'Failed', message: 'Timeout — 3 of 40 records pending' },
  ]);

  readonly smtpProfiles = signal<MockSmtpProfile[]>([
    { id: 1, profileName: 'IT Notifications', host: 'smtp.office365.com', fromAddress: 'it-assets@company.in', isDefault: true },
    { id: 2, profileName: 'HR Onboarding', host: 'smtp.office365.com', fromAddress: 'hr@company.in', isDefault: false },
  ]);

  readonly requestCategories = signal<{ id: number; categoryName: string }[]>([
    { id: 1, categoryName: 'Hardware' },
    { id: 2, categoryName: 'Software' },
    { id: 3, categoryName: 'Network' },
    { id: 4, categoryName: 'Access Request' },
    { id: 5, categoryName: 'New Joiner' },
  ]);

  readonly verificationCycle = signal({ id: 1, cycleName: 'FY26 Annual Cycle', isActive: true });

  /** Who the mock believes is calling. Set by the mock identity client. */
  readonly signedInName = signal('Vikram Singh');

  private sequences = { asset: 1_013, ticket: 127, allocation: 51, transfer: 21, generic: 900 };

  /* ------------------------------------------------------------- lookups */

  locationName(locationId: number | null): string | null {
    if (locationId === null) {
      return null;
    }

    return this.locations().find((location) => location.id === locationId)?.locationName ?? null;
  }

  employeeName(employeeId: number | null): string | null {
    if (employeeId === null) {
      return null;
    }

    return this.employees().find((employee) => employee.id === employeeId)?.fullName ?? null;
  }

  asset(assetId: number): MockAsset | undefined {
    return this.assets().find((asset) => asset.id === assetId);
  }

  assetLabel(assetId: number): string {
    const asset = this.asset(assetId);
    return asset ? `${asset.assetNumber} · ${asset.assetName}` : '—';
  }

  nextId(sequence: keyof typeof this.sequences): number {
    this.sequences[sequence] += 1;
    return this.sequences[sequence];
  }

  /* ------------------------------------------------------------ mutation */

  /**
   * Move an asset and record why, in one call.
   *
   * The event argument is not optional-by-omission anywhere it matters: every
   * caller that changes status, holder or location passes one, because the real
   * write port refuses to do the first without the second.
   */
  patchAsset(assetId: number, patch: Partial<MockAsset>, event: AssetEventItem | null): void {
    this.assets.update((assets) =>
      assets.map((asset) =>
        asset.id === assetId
          ? { ...asset, ...patch, events: event ? [...asset.events, event] : asset.events }
          : asset,
      ),
    );
  }

  event(eventType: string, description: string): AssetEventItem {
    return { occurredOnUtc: new Date().toISOString(), eventType, description };
  }

  notify(text: string, link: string | null = null): void {
    this.notifications.update((items) => [
      { id: this.nextId('generic'), text, createdOnUtc: new Date().toISOString(), isRead: false, link },
      ...items,
    ]);
  }

  /** True when this asset already has an allocation the database would keep. */
  hasActiveAllocation(assetId: number): boolean {
    return this.allocations().some(
      (allocation) =>
        allocation.assetId === assetId &&
        (allocation.status === 'Active' || allocation.status === 'ReturnRequested'),
    );
  }
}
