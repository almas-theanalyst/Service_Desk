/**
 * The navigation tree. Groups are presentation only — the leaves are the module
 * folders under `app/modules/`, named the same as the API modules (docs/04 §1).
 *
 * `capability` is the capability the route will require once identity is wired
 * (§2: never a role name). It is declared here so adding a screen means adding
 * its capability, not remembering to.
 */
export interface NavItem {
  readonly id: string;
  readonly text: string;
  readonly icon?: string;
  readonly path?: string;
  readonly capability?: string;
  readonly expanded?: boolean;
  /* Mutable array: DevExtreme's `items` binding takes `any[]` and rejects a
     readonly one. The contents are still treated as constant. */
  readonly items?: NavItem[];
}

export const NAV_ITEMS: NavItem[] = [
  { id: 'dashboard', text: 'Dashboard', icon: 'home', path: '/' },
  {
    id: 'assets-group',
    text: 'Assets',
    icon: 'box',
    expanded: true,
    items: [
      { id: 'assets', text: 'Asset Register', icon: 'detailslayout', path: '/assets' },
      { id: 'field-assets', text: 'Field Assets', icon: 'map', path: '/field-assets' },
      { id: 'discovery', text: 'Discovery', icon: 'search', path: '/discovery' },
    ],
  },
  {
    id: 'movement-group',
    text: 'Movement',
    icon: 'movetofolder',
    items: [
      { id: 'allocations', text: 'Allocations', icon: 'user', path: '/allocations' },
      { id: 'movements', text: 'Movements', icon: 'car', path: '/movements' },
      { id: 'transfers', text: 'Transfers', icon: 'export', path: '/transfers' },
    ],
  },
  {
    id: 'service-group',
    text: 'Service',
    icon: 'toolbox',
    items: [
      { id: 'service-desk', text: 'Service Desk', icon: 'help', path: '/service-desk' },
      { id: 'service-level', text: 'Service Levels', icon: 'clock', path: '/service-level' },
      { id: 'contracts', text: 'Contracts', icon: 'file', path: '/contracts' },
    ],
  },
  {
    id: 'compliance-group',
    text: 'Compliance',
    icon: 'checklist',
    items: [
      { id: 'verification', text: 'Verification', icon: 'todo', path: '/verification' },
      { id: 'audit', text: 'Audit Trail', icon: 'eyeopen', path: '/audit' },
    ],
  },
  {
    id: 'data-group',
    text: 'Data',
    icon: 'datausage',
    items: [
      { id: 'data-import', text: 'Data Import', icon: 'import', path: '/data-import' },
      { id: 'sap-sync', text: 'SAP Sync', icon: 'refresh', path: '/sap-sync' },
      { id: 'reports', text: 'Reports', icon: 'chart', path: '/reports' },
    ],
  },
  {
    id: 'setup-group',
    text: 'Setup',
    icon: 'preferences',
    items: [
      { id: 'organization', text: 'Organization', icon: 'hierarchy', path: '/organization' },
      { id: 'identity', text: 'Users & Roles', icon: 'group', path: '/identity' },
      { id: 'notifications', text: 'Notifications', icon: 'bell', path: '/notifications' },
    ],
  },
];
