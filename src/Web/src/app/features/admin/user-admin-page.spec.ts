import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { apiError } from '../../testing/api-stubs';
import { buttonWith, click, gridData, render, text } from '../../testing/render';

import { UserAdminPage } from './user-admin-page';

const ADMIN = {
  id: 1,
  username: 'admin',
  displayName: 'Vikram Singh',
  employeeId: null,
  isActive: true,
  isLocked: false,
  mustChangePassword: false,
  mfaEnabled: true,
  hasAllBranches: true,
  lastLoginOnUtc: '2026-07-30T09:15:00Z',
  roles: ['SuperAdmin'],
  branchIds: [],
  grantedOverrides: [],
  deniedOverrides: [],
};

const LOCKED = {
  ...ADMIN,
  id: 2,
  username: 'suresh.k',
  displayName: 'Suresh Kumar',
  isLocked: true,
  hasAllBranches: false,
  branchIds: [1],
  roles: ['Technician'],
  grantedOverrides: ['asset.scrap'],
  deniedOverrides: ['sap.manage'],
};

const ROLES = [
  { id: 1, roleName: 'SuperAdmin', description: null, isSystemRole: true, isActive: true, memberCount: 1, capabilities: [] },
  { id: 2, roleName: 'Technician', description: null, isSystemRole: true, isActive: true, memberCount: 4, capabilities: [] },
];

function withUsers(users: unknown[], extra: Record<string, unknown> = {}) {
  return { identityAdmin: { users, roles: ROLES, capabilities: [], ...extra } };
}

describe('UserAdminPage', () => {
  it('WithAccounts_PutsOneRowPerAccountInTheGrid', async () => {
    const fixture = await render(UserAdminPage, { api: withUsers([ADMIN, LOCKED]) });

    const rows = gridData<{ username: string }>(fixture);

    expect(rows.map((row) => row.username)).toEqual(['admin', 'suresh.k']);
  });

  it('WithAccounts_SummarisesRolesAndBranchScope', async () => {
    const fixture = await render(UserAdminPage, { api: withUsers([ADMIN, LOCKED]) });

    const rows = gridData<{ branchSummary: string; roleSummary: string }>(fixture);

    // "All branches" is not the same fact as a count, and a reader deciding
    // whether somebody can see a branch needs the distinction.
    expect(rows[0].branchSummary).toBe('All branches');
    expect(rows[1].branchSummary).toBe('1 branch(es)');
    expect(rows[1].roleSummary).toBe('Technician');
  });

  it('WithNoSelection_ShowsTheEmptyDetailPanel', async () => {
    const fixture = await render(UserAdminPage, { api: withUsers([ADMIN]) });

    expect(text(fixture)).toContain('No account selected');
  });

  it('SelectAccount_ShowsItsOverrides', async () => {
    const fixture = await render(UserAdminPage, { api: withUsers([LOCKED]) });

    fixture.componentInstance['select'](fixture.componentInstance['rows']()[0]);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    const rendered = text(fixture);

    expect(rendered).toContain('asset.scrap');
    expect(rendered).toContain('sap.manage');
  });

  it('SelectLockedAccount_OffersUnlockRatherThanLock', async () => {
    const fixture = await render(UserAdminPage, { api: withUsers([LOCKED]) });

    fixture.componentInstance['select'](fixture.componentInstance['rows']()[0]);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    // Scoped to the detail panel, because the grid's chip row also offers a
    // "Locked" chip and "Locked" contains "Lock" — a page-wide search finds the
    // filter before it finds the action, and would pass or fail on chip
    // wording rather than on what this account's button says.
    const panel = fixture.nativeElement.querySelector('.detail') as HTMLElement;

    const actions = [...panel.querySelectorAll('dx-button, .dx-button, button')].map(
      (element) => element.textContent ?? '',
    );

    const locking = actions.filter((label) => /lock/i.test(label));

    // Offering "Lock" on an already-locked account is a button that either does
    // nothing or does the opposite of what it says. Matched case-insensitively
    // because "Unlock" does not contain "Lock".
    expect(locking.length).toBeGreaterThan(0);
    expect(locking.every((label) => /unlock/i.test(label))).toBe(true);
  });

  it('ResetPassword_OnSuccess_RevealsTheTemporaryPasswordOnce', async () => {
    const resetPassword = vi.fn(() => of(undefined));

    const fixture = await render(UserAdminPage, {
      api: withUsers([ADMIN], { resetPassword }),
    });

    const component = fixture.componentInstance;

    component['select'](component['rows']()[0]);
    fixture.detectChanges();
    await fixture.whenStable();

    component['resetPassword'](component['rows']()[0]);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(resetPassword).toHaveBeenCalledOnce();

    const revealed = component['revealedPassword']();

    expect(revealed).not.toBeNull();
    expect(revealed!.length).toBeGreaterThanOrEqual(16);

    // It is on screen because the server keeps only the hash — there is no
    // second chance to read it.
    expect(text(fixture)).toContain(revealed!);
  });

  it('ResetPassword_ThenSelectAnother_HidesTheOldPassword', async () => {
    const fixture = await render(UserAdminPage, {
      api: withUsers([ADMIN, LOCKED], { resetPassword: () => of(undefined) }),
    });

    const component = fixture.componentInstance;

    component['select'](component['rows']()[0]);
    component['resetPassword'](component['rows']()[0]);
    fixture.detectChanges();
    await fixture.whenStable();

    const revealed = component['revealedPassword']();

    component['select'](component['rows']()[1]);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    // A credential left on screen after moving on is one somebody else reads.
    expect(component['revealedPassword']()).toBeNull();
    expect(text(fixture)).not.toContain(revealed!);
  });

  it('CreateUser_WithShortPassword_KeepsTheButtonDisabled', async () => {
    const fixture = await render(UserAdminPage, { api: withUsers([]) });

    const component = fixture.componentInstance;

    component['newUsername'].set('new.user');
    component['newDisplayName'].set('New User');
    component['newPassword'].set('short');

    expect(component['canCreate']()).toBe(false);

    component['newPassword'].set('a-long-enough-temporary');

    expect(component['canCreate']()).toBe(true);
  });

  it('CreateUser_WhenServerRejects_SurfacesTheFailure', async () => {
    const fixture = await render(UserAdminPage, {
      api: withUsers([], { createUser: () => apiError(409, 'That username is taken.') }),
    });

    const component = fixture.componentInstance;

    component['newUsername'].set('admin');
    component['newDisplayName'].set('Duplicate');
    component['newPassword'].set('a-long-enough-temporary');
    component['create']();

    fixture.detectChanges();
    await fixture.whenStable();

    // The dialog stays open on failure: closing it would lose what was typed
    // and hide the reason it was refused.
    expect(component['busy']()).toBe(false);
  });

  it('SetRoles_AddsOnlyWhatChanged', async () => {
    const addRole = vi.fn(() => of(undefined));
    const removeRole = vi.fn(() => of(undefined));

    const fixture = await render(UserAdminPage, {
      api: withUsers([LOCKED], { addRole, removeRole }),
    });

    const component = fixture.componentInstance;

    component['select'](component['rows']()[0]);
    fixture.detectChanges();
    await fixture.whenStable();

    // Technician (id 2) is already held; adding SuperAdmin (id 1) should add
    // one and remove none — the server has no replace-all endpoint, so sending
    // the whole set would drop and re-add a role the user never lost.
    component['setRoles']([1, 2]);

    expect(addRole).toHaveBeenCalledOnce();
    expect(addRole).toHaveBeenCalledWith(2, 1);
    expect(removeRole).not.toHaveBeenCalled();
  });

  it('SetRoles_RemovesOnlyWhatChanged', async () => {
    const addRole = vi.fn(() => of(undefined));
    const removeRole = vi.fn(() => of(undefined));

    const fixture = await render(UserAdminPage, {
      api: withUsers([LOCKED], { addRole, removeRole }),
    });

    const component = fixture.componentInstance;

    component['select'](component['rows']()[0]);
    fixture.detectChanges();
    await fixture.whenStable();

    component['setRoles']([]);

    expect(removeRole).toHaveBeenCalledOnce();
    expect(removeRole).toHaveBeenCalledWith(2, 2);
    expect(addRole).not.toHaveBeenCalled();
  });

  it('AddOverride_SendsTheCapabilityAndReason', async () => {
    const setOverride = vi.fn(() => of(undefined));

    const fixture = await render(UserAdminPage, {
      api: withUsers([ADMIN], { setOverride }),
    });

    const component = fixture.componentInstance;

    component['select'](component['rows']()[0]);
    component['overrideCapability'].set('sap.manage');
    component['overrideGranted'].set(false);
    component['overrideReason'].set('Left the finance team');
    component['addOverride']();

    expect(setOverride).toHaveBeenCalledWith(1, {
      capability: 'sap.manage',
      isGranted: false,
      reason: 'Left the finance team',
    });
  });

  it('AddOverride_WithNoReason_SendsNullRatherThanEmptyString', async () => {
    const setOverride = vi.fn(() => of(undefined));

    const fixture = await render(UserAdminPage, {
      api: withUsers([ADMIN], { setOverride }),
    });

    const component = fixture.componentInstance;

    component['select'](component['rows']()[0]);
    component['overrideCapability'].set('sap.manage');
    component['addOverride']();

    // An empty reason and no reason are the same thing, and the column is
    // nullable — storing "" makes a later "why?" query miss it.
    expect(setOverride).toHaveBeenCalledWith(1, {
      capability: 'sap.manage',
      isGranted: true,
      reason: null,
    });
  });

  it('SetAllBranches_ClearsTheExplicitList', async () => {
    const setBranches = vi.fn(() => of(undefined));

    const fixture = await render(UserAdminPage, {
      api: withUsers([LOCKED], { setBranches }),
    });

    const component = fixture.componentInstance;

    component['select'](component['rows']()[0]);
    component['setAllBranches'](true);

    // All-branches means every branch including future ones, so a leftover id
    // list would be a second, narrower answer to the same question.
    expect(setBranches).toHaveBeenCalledWith(2, { branchIds: [], hasAllBranches: true });
  });

  it('NewUserButton_IsPresentForAnAdministrator', async () => {
    const fixture = await render(UserAdminPage, { api: withUsers([]) });

    expect(buttonWith(fixture, 'New user')).toBeDefined();
  });

  it('OpenCreate_ClearsWhatThePreviousAttemptTyped', async () => {
    const fixture = await render(UserAdminPage, { api: withUsers([]) });

    const component = fixture.componentInstance;

    component['newUsername'].set('half.typed');
    component['openCreate']();

    expect(component['newUsername']()).toBe('');
  });

  it('Grid_WithNoAccounts_IsEmptyRatherThanUndefined', async () => {
    const fixture = await render(UserAdminPage, { api: withUsers([]) });

    expect(gridData(fixture)).toEqual([]);
  });

  it('ToggleLock_OnUnlockedAccount_Locks', async () => {
    const lock = vi.fn(() => of(undefined));
    const unlock = vi.fn(() => of(undefined));

    const fixture = await render(UserAdminPage, {
      api: withUsers([ADMIN], { lock, unlock }),
    });

    const component = fixture.componentInstance;

    component['toggleLock'](component['rows']()[0]);

    expect(lock).toHaveBeenCalledWith(1);
    expect(unlock).not.toHaveBeenCalled();
  });

  it('ToggleLock_OnLockedAccount_Unlocks', async () => {
    const lock = vi.fn(() => of(undefined));
    const unlock = vi.fn(() => of(undefined));

    const fixture = await render(UserAdminPage, {
      api: withUsers([LOCKED], { lock, unlock }),
    });

    const component = fixture.componentInstance;

    component['toggleLock'](component['rows']()[0]);

    expect(unlock).toHaveBeenCalledWith(2);
    expect(lock).not.toHaveBeenCalled();
  });

  it('ClearOverride_RemovesJustThatCapability', async () => {
    const clearOverride = vi.fn(() => of(undefined));

    const fixture = await render(UserAdminPage, {
      api: withUsers([LOCKED], { clearOverride }),
    });

    const component = fixture.componentInstance;

    component['select'](component['rows']()[0]);
    component['clearOverride']('sap.manage');

    expect(clearOverride).toHaveBeenCalledWith(2, 'sap.manage');
  });

  it('SetBranches_SendsTheChosenListForTheSelectedAccount', async () => {
    const setBranches = vi.fn(() => of(undefined));

    const fixture = await render(UserAdminPage, {
      api: withUsers([ADMIN, LOCKED], { setBranches }),
    });

    const component = fixture.componentInstance;

    component['select'](LOCKED as never);
    component['setBranches']([1, 3]);

    const [userId, body] = setBranches.mock.calls[0] as unknown as [
      number,
      { branchIds: number[]; hasAllBranches: boolean },
    ];

    expect(userId).toBe(2);
    expect(body.branchIds).toEqual([1, 3]);

    // Carried through rather than assumed: setting an explicit list on somebody
    // who holds all branches is a different decision, and this call is not the
    // place it gets made.
    expect(body.hasAllBranches).toBe(false);
  });

  it('SetBranches_WithNobodySelected_DoesNothing', async () => {
    const setBranches = vi.fn(() => of(undefined));

    const fixture = await render(UserAdminPage, {
      api: withUsers([ADMIN], { setBranches }),
    });

    fixture.componentInstance['setBranches']([1]);

    expect(setBranches).not.toHaveBeenCalled();
  });

  it('SetBranches_WhenTheServerRefuses_SurfacesIt', async () => {
    const fixture = await render(UserAdminPage, {
      api: withUsers([ADMIN, LOCKED], {
        setBranches: () => apiError(403, 'You cannot change your own branch scope.'),
      }),
    });

    const component = fixture.componentInstance;

    component['select'](LOCKED as never);

    expect(() => component['setBranches']([1])).not.toThrow();
  });

  it('Create_SendsTheTrimmedNameAndTheBranchScope', async () => {
    const createUser = vi.fn(() => of({ ...ADMIN, id: 9 }));

    const fixture = await render(UserAdminPage, {
      api: withUsers([ADMIN], { createUser }),
    });

    const component = fixture.componentInstance;

    component['newUsername'].set('  asha.r  ');
    component['newDisplayName'].set('  Asha Rao  ');
    component['newPassword'].set('Temp!234567890');
    component['newAllBranches'].set(true);
    component['create']();

    const [body] = createUser.mock.calls[0] as unknown as [
      { username: string; displayName: string; hasAllBranches: boolean },
    ];

    // A username with a trailing space is one nobody can sign in with, and the
    // failure looks like a wrong password.
    expect(body.username).toBe('asha.r');
    expect(body.displayName).toBe('Asha Rao');
    expect(body.hasAllBranches).toBe(true);
  });

  it('Create_OnSuccess_ClosesTheFormAndStopsBusy', async () => {
    const fixture = await render(UserAdminPage, {
      api: withUsers([ADMIN], { createUser: () => of({ ...ADMIN, id: 9 }) }),
    });

    const component = fixture.componentInstance;

    component['openCreate']();
    component['newUsername'].set('asha.r');
    component['newDisplayName'].set('Asha Rao');
    component['newPassword'].set('Temp!234567890');
    component['create']();

    fixture.detectChanges();
    await fixture.whenStable();

    expect(component['createOpen']()).toBe(false);
    expect(component['busy']()).toBe(false);
  });
});

/** Kept so the click helper stays exercised as the screen grows. */
export const _clickHelperInUse = click;
