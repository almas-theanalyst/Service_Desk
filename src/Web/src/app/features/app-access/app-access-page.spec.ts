import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { Capabilities } from '../../core/auth/capabilities';
import { apiError } from '../../testing/api-stubs';
import { gridData, render, rowActions } from '../../testing/render';

import { AppAccessPage } from './app-access-page';

const ACTIVE_GRANT = {
  id: 1,
  employeeId: 9,
  employeeName: 'Suresh Kumar',
  applicationName: 'SAP GUI',
  applicationLoginId: 'skumar',
  grantedOnUtc: '2026-01-04T09:00:00Z',
  revokedOnUtc: null,
  isActive: true,
};

const REVOKED_GRANT = {
  ...ACTIVE_GRANT,
  id: 2,
  employeeName: 'Anita R',
  revokedOnUtc: '2026-06-30T09:00:00Z',
  isActive: false,
};

const EMPLOYEES = [
  {
    id: 9,
    employeeCode: 'EMP-0009',
    fullName: 'Suresh Kumar',
    departmentName: 'IT',
    locationName: 'Bengaluru',
    reportingManagerName: null,
    heldAssetCount: 2,
  },
];

const APPLICATIONS = [{ id: 4, applicationName: 'SAP GUI', isActive: true }];

const MANAGER = [Capabilities.appAccessManage, Capabilities.organizationView];

function api(grants: unknown[], extra: Record<string, unknown> = {}) {
  return {
    appAccess: { grants, ...extra },
    organization: { employees: EMPLOYEES, applications: APPLICATIONS },
  };
}

describe('AppAccessPage', () => {
  it('WithGrants_PutsThemInTheGrid', async () => {
    const fixture = await render(AppAccessPage, {
      api: api([ACTIVE_GRANT, REVOKED_GRANT]),
      capabilities: MANAGER,
    });

    const rows = gridData<{ employeeName: string }>(fixture);

    expect(rows.map((row) => row.employeeName)).toEqual(['Suresh Kumar', 'Anita R']);
  });

  it('RevokedGrants_StayVisible', async () => {
    const fixture = await render(AppAccessPage, {
      api: api([ACTIVE_GRANT, REVOKED_GRANT]),
      capabilities: MANAGER,
    });

    // Rows are never deleted: offboarding is an audit trail, and "who had
    // access to SAP in June" is exactly the question this answers.
    expect(gridData(fixture)).toHaveLength(2);
  });

  it('Grant_NeedsBothAnEmployeeAndAnApplication', async () => {
    const grant = vi.fn(() => of({ id: 1 }));

    const fixture = await render(AppAccessPage, {
      api: api([], { grant }),
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['employeeId'].set(9);
    component['grant']();

    expect(grant).not.toHaveBeenCalled();

    component['applicationId'].set(4);
    component['grant']();

    expect(grant).toHaveBeenCalledOnce();
  });

  it('Grant_SendsANullLoginIdRatherThanGuessingOne', async () => {
    const grant = vi.fn(() => of({ id: 1 }));

    const fixture = await render(AppAccessPage, {
      api: api([], { grant }),
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['employeeId'].set(9);
    component['applicationId'].set(4);
    component['grant']();

    const [request] = grant.mock.calls[0] as unknown as [{ applicationLoginId: string | null }];

    // The account name in the target system is captured where that system is
    // administered. Deriving one here would be a guess written to a record.
    expect(request.applicationLoginId).toBeNull();
  });

  it('Revoke_CallsRevokeForThatGrant', async () => {
    const revoke = vi.fn(() => of(undefined));

    const fixture = await render(AppAccessPage, {
      api: api([ACTIVE_GRANT], { revoke }),
      capabilities: MANAGER,
    });

    fixture.componentInstance['revoke'](1);

    expect(revoke).toHaveBeenCalledWith(1);
  });

  it('Revoke_WhenRefused_LeavesTheRowActive', async () => {
    const fixture = await render(AppAccessPage, {
      api: api([ACTIVE_GRANT], { revoke: () => apiError(409, 'Already revoked.') }),
      capabilities: MANAGER,
    });

    fixture.componentInstance['revoke'](1);

    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(gridData(fixture)).toHaveLength(1);
  });

  it('Pickers_OfferTheEmployeesAndApplicationsOnFile', async () => {
    const fixture = await render(AppAccessPage, {
      api: api([]),
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    expect(component['employeeItems']()).toHaveLength(1);

    // The applications list comes from the organisation module, not from a
    // second copy kept beside the grants.
    expect(component['applicationItems']()).toHaveLength(1);
  });

  it('AnActiveGrant_OffersRevoke', async () => {
    const fixture = await render(AppAccessPage, {
      api: api([ACTIVE_GRANT]),
      capabilities: MANAGER,
    });

    expect(rowActions(fixture, ACTIVE_GRANT).text).toContain('Revoke');
  });

  it('AnAlreadyRevokedGrant_OffersNothing', async () => {
    const fixture = await render(AppAccessPage, {
      api: api([REVOKED_GRANT]),
      capabilities: MANAGER,
    });

    // Revoking twice would overwrite the date the access actually ended, which
    // is the one fact a leavers audit asks this screen for.
    expect(rowActions(fixture, REVOKED_GRANT).buttons).toHaveLength(0);
  });
});
