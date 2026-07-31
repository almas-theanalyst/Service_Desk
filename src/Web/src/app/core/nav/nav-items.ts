import type { NavBadges } from '../api/models';
import { Capabilities } from '../auth/capabilities';

/** One entry in the shell's side navigation. */
export interface NavItem {
  readonly text: string;
  /** 24-box SVG path, drawn inline — the design's icon set, not DevExtreme's. */
  readonly icon: string;
  readonly path: string;
  /**
   * Capability needed to see this item, or null when everyone signed in may.
   *
   * Hiding an item is a courtesy, not a control — the API authorises every
   * request regardless. It matters because a user who opens a screen and gets a
   * 403 reads it as the system being broken, not as a permission they were
   * never given.
   */
  readonly capability: string | null;
  /**
   * Which count this item shows, if any.
   *
   * Only where the badge genuinely counts that module's own work. Movements,
   * Transfers and Acknowledgements have no count of their own in
   * {@link NavBadges}, and borrowing a neighbouring module's number puts a
   * confident wrong figure on screen — worse than no badge, because a wrong
   * number gets acted on.
   */
  readonly badge?: keyof NavBadges;
}

const ICONS = {
  dashboard: 'M3 11l9-8 9 8v9a1 1 0 01-1 1h-5v-7h-6v7H4a1 1 0 01-1-1z',
  myAssets: 'M4 8h16v12H4zM8 8V6a2 2 0 012-2h4a2 2 0 012 2v2',
  assets: 'M4 4h7v7H4zM13 4h7v7h-7zM4 13h7v7H4zM13 13h7v7h-7z',
  allocations: 'M7 4v13m0 0l-3-3m3 3l3-3M17 20V7m0 0l-3 3m3-3l3 3',
  serviceDesk: 'M4 13a8 8 0 0116 0M4 13v4a2 2 0 002 2h1v-6H4m16 0h-3v6h1a2 2 0 002-2v-4',
  movements:
    'M3 7h11v9H3zM14 10h4l3 3v3h-7zM7.5 18.5a1.5 1.5 0 110-3 1.5 1.5 0 010 3zM17.5 18.5a1.5 1.5 0 110-3 1.5 1.5 0 010 3z',
  transfers: 'M8 7h13m0 0l-4-4m4 4l-4 4M16 17H3m0 0l4 4m-4-4l4-4',
  verification: 'M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14 14h3v3h-3zM20 17v3h-3',
  contracts: 'M6 3h9l4 4v14H6zM14 3v5h5',
  qr: 'M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14 14h2v2h-2zM18 14h2v2h-2zM14 18h2v2h-2zM18 18h2v2h-2',
  acknowledgements: 'M9 12l2 2 4-4M12 21a9 9 0 100-18 9 9 0 000 18z',
  organization: 'M3 21h18M5 21V7l7-4 7 4v14M9 9h.01M9 13h.01M15 9h.01M15 13h.01M10 21v-4h4v4',
  customFields: 'M4 6h16M4 12h10M4 18h7M18 15v6M15 18h6',
  appAccess: 'M15 7a2 2 0 012 2m4 0a6 6 0 01-7.7 5.7L9 19H7v2H4a1 1 0 01-1-1v-2.6a1 1 0 01.3-.7l6-6A6 6 0 1121 9z',
  devices: 'M4 4h16v10H4zM8 20h8M12 14v6M7 8l2 2 3-4 2 3h3',
  sap: 'M4 12a8 8 0 0113.7-5.7L20 8M20 4v4h-4M20 12a8 8 0 01-13.7 5.7L4 16M4 20v-4h4',
  reports: 'M5 20v-8M11 20V6M17 20v-4',
  settings:
    'M12 15a3 3 0 100-6 3 3 0 000 6zM19 12a7 7 0 00-.1-1.2l2-1.5-2-3.4-2.3 1a7 7 0 00-2-1.2L14 3h-4l-.5 2.7a7 7 0 00-2 1.2l-2.4-1-2 3.4 2 1.5A7 7 0 005 12a7 7 0 00.1 1.2l-2 1.5 2 3.4 2.3-1a7 7 0 002 1.2L10 21h4l.5-2.7a7 7 0 002-1.2l2.4 1 2-3.4-2-1.5a7 7 0 00.1-1.2z',
  notifications: 'M6 9a6 6 0 1112 0c0 5 2 6 2 6H4s2-1 2-6M10 20a2 2 0 004 0',
} as const;

/**
 * Every screen the shell can reach, in the order the design lists them.
 *
 * The capability against each item mirrors the one its endpoints carry, so the
 * nav and the API agree about who may see what without either restating the
 * other's rules.
 *
 * Two entries deviate from the prototype's role gating, deliberately:
 *
 *   - **My assets** is open to everyone signed in. It shows only the caller's
 *     own allocations — the API scopes it to the token's employee — so there is
 *     nothing for a capability to protect, and hiding it from administrators
 *     would mean an administrator who holds a laptop has nowhere to return it.
 *   - **Allocations** is gated on `allocation.approve`, not `allocation.view`.
 *     The screen is the approval register; an employee holds `allocation.view`
 *     purely to read their own row through `/mine`.
 */
export const NAV_ITEMS: readonly NavItem[] = [
  { text: 'Dashboard', icon: ICONS.dashboard, path: '/dashboard', capability: Capabilities.reportView },
  { text: 'My assets', icon: ICONS.myAssets, path: '/my-assets', capability: null },
  { text: 'Assets', icon: ICONS.assets, path: '/assets', capability: Capabilities.assetView },
  {
    text: 'Allocations', icon: ICONS.allocations, path: '/allocations',
    capability: Capabilities.allocationApprove, badge: 'pendingAllocations',
  },
  {
    text: 'Service desk', icon: ICONS.serviceDesk, path: '/service-desk',
    capability: Capabilities.requestView, badge: 'openTickets',
  },
  {
    text: 'Movements', icon: ICONS.movements, path: '/movements',
    capability: Capabilities.movementView,
  },
  {
    text: 'Transfers', icon: ICONS.transfers, path: '/transfers',
    capability: Capabilities.transferView,
  },
  {
    text: 'Verification', icon: ICONS.verification, path: '/verification',
    capability: Capabilities.verificationView,
  },
  {
    text: 'Contracts', icon: ICONS.contracts, path: '/contracts',
    capability: Capabilities.contractManage, badge: 'expiringContracts',
  },
  { text: 'QR labels', icon: ICONS.qr, path: '/qr-labels', capability: Capabilities.qrLabelPrint },
  {
    text: 'Acknowledgements', icon: ICONS.acknowledgements, path: '/acknowledgements',
    capability: Capabilities.acknowledgementManage,
  },
  {
    text: 'Organization', icon: ICONS.organization, path: '/organization',
    capability: Capabilities.organizationView,
  },
  {
    text: 'Custom fields', icon: ICONS.customFields, path: '/custom-fields',
    capability: Capabilities.customFieldManage,
  },
  {
    text: 'App access', icon: ICONS.appAccess, path: '/app-access',
    capability: Capabilities.appAccessManage,
  },
  {
    text: 'Devices', icon: ICONS.devices, path: '/devices',
    capability: Capabilities.deviceView, badge: 'deviceAlerts',
  },
  {
    text: 'SAP sync', icon: ICONS.sap, path: '/sap-sync',
    capability: Capabilities.sapManage, badge: 'failedSapSyncs',
  },
  { text: 'Reports', icon: ICONS.reports, path: '/reports', capability: Capabilities.reportView },
  {
    text: 'Software', icon: ICONS.devices, path: '/software',
    capability: Capabilities.deviceView,
  },
  {
    text: 'Users', icon: ICONS.appAccess, path: '/admin/users',
    capability: Capabilities.userManage,
  },
  {
    text: 'Roles', icon: ICONS.appAccess, path: '/admin/roles',
    capability: Capabilities.userManage,
  },
  { text: 'Settings', icon: ICONS.settings, path: '/settings', capability: Capabilities.settingsManage },
  {
    text: 'Notifications', icon: ICONS.notifications, path: '/notifications',
    capability: null, badge: 'unreadNotifications',
  },
];
