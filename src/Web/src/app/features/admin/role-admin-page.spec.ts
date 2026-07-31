import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { apiError } from '../../testing/api-stubs';
import { buttonWith, render, text } from '../../testing/render';

import { RoleAdminPage } from './role-admin-page';

const ROLES = [
  {
    id: 1,
    roleName: 'SuperAdmin',
    description: 'Everything',
    isSystemRole: true,
    isActive: true,
    memberCount: 2,
    capabilities: ['asset.view', 'asset.scrap'],
  },
  {
    id: 2,
    roleName: 'Technician',
    description: 'Fixes things',
    isSystemRole: true,
    isActive: true,
    memberCount: 9,
    capabilities: ['asset.view'],
  },
];

const CAPABILITIES = [
  { name: 'asset.view', module: 'Assets', description: 'See the register' },
  { name: 'asset.scrap', module: 'Assets', description: 'Retire an asset' },
  { name: 'sap.manage', module: 'SAP', description: 'Run a sync' },
];

function withRoles(extra: Record<string, unknown> = {}) {
  return { identityAdmin: { roles: ROLES, capabilities: CAPABILITIES, ...extra } };
}

describe('RoleAdminPage', () => {
  it('WithRoles_RendersEveryRoleAsAColumn', async () => {
    const fixture = await render(RoleAdminPage, { api: withRoles() });

    const rendered = text(fixture);

    expect(rendered).toContain('SuperAdmin');
    expect(rendered).toContain('Technician');
  });

  it('WithRoles_ShowsHowManyPeopleHoldEachOne', async () => {
    const fixture = await render(RoleAdminPage, { api: withRoles() });

    // Removing a capability from a role nine people hold is a different
    // decision from removing it from one nobody holds.
    expect(text(fixture)).toContain('9 member(s)');
  });

  it('WithSeededRole_SaysItWasSeeded', async () => {
    const fixture = await render(RoleAdminPage, { api: withRoles() });

    expect(text(fixture)).toContain('seeded');
  });

  it('Capabilities_AreGroupedByModule', async () => {
    const fixture = await render(RoleAdminPage, { api: withRoles() });

    const groups = fixture.componentInstance['groups']();

    // Alphabetical order across thirty near-identical strings puts asset.scrap
    // between app-access.manage and contract.manage, which reads as noise.
    expect(groups.map((group) => group.module)).toEqual(['Assets', 'SAP']);
    expect(groups[0].capabilities).toHaveLength(2);
  });

  it('Holds_ForACapabilityTheRoleHas_IsTrue', async () => {
    const fixture = await render(RoleAdminPage, { api: withRoles() });

    const component = fixture.componentInstance;

    expect(component['holds'](ROLES[0], 'asset.scrap')).toBe(true);
    expect(component['holds'](ROLES[1], 'asset.scrap')).toBe(false);
  });

  it('Toggle_On_GrantsThatOneCapability', async () => {
    const grantRoleCapability = vi.fn(() => of(undefined));
    const revokeRoleCapability = vi.fn(() => of(undefined));

    const fixture = await render(RoleAdminPage, {
      api: withRoles({ grantRoleCapability, revokeRoleCapability }),
    });

    fixture.componentInstance['toggle'](ROLES[1], 'asset.scrap', true);

    // One change, one call. A save-the-matrix button would post sixty
    // grants and revokes to record one tick, each an audit row.
    expect(grantRoleCapability).toHaveBeenCalledOnce();
    expect(grantRoleCapability).toHaveBeenCalledWith(2, 'asset.scrap');
    expect(revokeRoleCapability).not.toHaveBeenCalled();
  });

  it('Toggle_Off_RevokesThatOneCapability', async () => {
    const grantRoleCapability = vi.fn(() => of(undefined));
    const revokeRoleCapability = vi.fn(() => of(undefined));

    const fixture = await render(RoleAdminPage, {
      api: withRoles({ grantRoleCapability, revokeRoleCapability }),
    });

    fixture.componentInstance['toggle'](ROLES[0], 'asset.scrap', false);

    expect(revokeRoleCapability).toHaveBeenCalledWith(1, 'asset.scrap');
    expect(grantRoleCapability).not.toHaveBeenCalled();
  });

  it('Toggle_WithNullFromTheCheckbox_RevokesRatherThanGuessing', async () => {
    const grantRoleCapability = vi.fn(() => of(undefined));
    const revokeRoleCapability = vi.fn(() => of(undefined));

    const fixture = await render(RoleAdminPage, {
      api: withRoles({ grantRoleCapability, revokeRoleCapability }),
    });

    // dx-check-box emits null for indeterminate. Treating that as a grant
    // would hand out a capability nobody ticked.
    fixture.componentInstance['toggle'](ROLES[0], 'asset.scrap', null);

    expect(revokeRoleCapability).toHaveBeenCalledOnce();
    expect(grantRoleCapability).not.toHaveBeenCalled();
  });

  it('CreateRole_WithNoName_KeepsTheButtonDisabled', async () => {
    const fixture = await render(RoleAdminPage, { api: withRoles() });

    const component = fixture.componentInstance;

    expect(component['canCreate']()).toBe(false);

    component['newRoleName'].set('Branch Auditor');

    expect(component['canCreate']()).toBe(true);
  });

  it('CreateRole_WithNoDescription_SendsNullRatherThanEmptyString', async () => {
    const createRole = vi.fn(() => of(ROLES[0]));

    const fixture = await render(RoleAdminPage, { api: withRoles({ createRole }) });

    const component = fixture.componentInstance;

    component['newRoleName'].set('Branch Auditor');
    component['create']();

    expect(createRole).toHaveBeenCalledWith({ roleName: 'Branch Auditor', description: null });
  });

  it('CreateRole_OnSuccess_ClosesTheDialog', async () => {
    const fixture = await render(RoleAdminPage, {
      api: withRoles({ createRole: () => of(ROLES[0]) }),
    });

    const component = fixture.componentInstance;

    component['openCreate']();
    component['newRoleName'].set('Branch Auditor');
    component['create']();

    expect(component['createOpen']()).toBe(false);
    expect(component['busy']()).toBe(false);
  });

  it('CreateRole_WhenServerRejects_LeavesTheDialogOpen', async () => {
    const fixture = await render(RoleAdminPage, {
      api: withRoles({ createRole: () => apiError(409, 'That role already exists.') }),
    });

    const component = fixture.componentInstance;

    component['openCreate']();
    component['newRoleName'].set('SuperAdmin');
    component['create']();

    fixture.detectChanges();
    await fixture.whenStable();

    // Closing on failure loses what was typed and hides why it was refused.
    expect(component['createOpen']()).toBe(true);
    expect(component['busy']()).toBe(false);
  });

  it('OpenCreate_ClearsWhatThePreviousAttemptTyped', async () => {
    const fixture = await render(RoleAdminPage, { api: withRoles() });

    const component = fixture.componentInstance;

    component['newRoleName'].set('half typed');
    component['openCreate']();

    expect(component['newRoleName']()).toBe('');
  });

  it('WithNoRoles_ShowsTheEmptyState', async () => {
    const fixture = await render(RoleAdminPage, {
      api: { identityAdmin: { roles: [], capabilities: [] } },
    });

    expect(text(fixture)).toContain('No roles');
  });

  it('NewRoleButton_IsPresent', async () => {
    const fixture = await render(RoleAdminPage, { api: withRoles() });

    expect(buttonWith(fixture, 'New role')).toBeDefined();
  });
});
