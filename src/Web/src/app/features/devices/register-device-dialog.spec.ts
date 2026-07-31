import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { apiError } from '../../testing/api-stubs';
import { render } from '../../testing/render';

import { RegisterDeviceDialog } from './register-device-dialog';

const DEVICE = {
  id: 41,
  hostname: 'BLR-LAP-0184',
  serialNumber: 'JH9K2L3',
  operatingSystem: 'Windows 11 Pro',
  status: 'Unlinked',
  lastSeenOnUtc: '2026-07-30T06:12:00Z',
};

const CATEGORIES = [
  { id: 4, categoryName: 'Laptop' },
  { id: 5, categoryName: 'Desktop' },
];

const LOCATIONS = [
  { id: 2, locationName: 'Bengaluru', city: 'Bengaluru', isActive: true, assetCount: 12 },
];

function api(extra: Record<string, unknown> = {}) {
  return {
    devices: extra,
    assets: { categories: CATEGORIES },
    organization: { locations: LOCATIONS },
  };
}

/**
 * Turning a discovered machine into an asset.
 *
 * The dialog exists because three facts are not in the agent's report — the
 * asset number the organisation files it under, the category, and the branch.
 * Everything else is taken from the discovery row, so the tests here are about
 * what it refuses to send and what it copies rather than retypes.
 */
describe('RegisterDeviceDialog', () => {
  const inputs = { device: DEVICE };

  it('CanSubmit_WithNothingFilledIn_IsFalse', async () => {
    const fixture = await render(RegisterDeviceDialog, { api: api(), inputs });

    expect(fixture.componentInstance['canSubmit']()).toBe(false);
  });

  it('CanSubmit_WithAnAssetNumberButNoCategory_IsFalse', async () => {
    const fixture = await render(RegisterDeviceDialog, { api: api(), inputs });

    fixture.componentInstance['assetNumber'].set('LAP-2026-0184');

    // The category drives depreciation and the whole reporting split. An asset
    // filed under nothing shows up in no report anybody runs.
    expect(fixture.componentInstance['canSubmit']()).toBe(false);
  });

  it('CanSubmit_WithOnlyWhitespaceForAnAssetNumber_IsFalse', async () => {
    const fixture = await render(RegisterDeviceDialog, { api: api(), inputs });

    const component = fixture.componentInstance;

    component['assetNumber'].set('   ');
    component['categoryId'].set(4);

    // A register keyed on " " is a register with a row nobody can search for.
    expect(component['canSubmit']()).toBe(false);
  });

  it('CanSubmit_WithoutABranch_IsTrue', async () => {
    const fixture = await render(RegisterDeviceDialog, { api: api(), inputs });

    const component = fixture.componentInstance;

    component['assetNumber'].set('LAP-2026-0184');
    component['categoryId'].set(4);

    // Branch is genuinely optional — kit in transit or sitting in a central
    // store belongs to no branch yet, and forcing a wrong one is worse.
    expect(component['canSubmit']()).toBe(true);
  });

  it('Submit_SendsTheDiscoveryIdAndTheThreeAnswers', async () => {
    const register = vi.fn(() => of(undefined));

    const fixture = await render(RegisterDeviceDialog, { api: api({ register }), inputs });

    const component = fixture.componentInstance;

    component['assetNumber'].set('LAP-2026-0184');
    component['categoryId'].set(4);
    component['locationId'].set(2);
    component['submit']();

    const [deviceId, body] = register.mock.calls[0] as unknown as [
      number,
      { assetNumber: string; assetCategoryId: number; locationId: number | null },
    ];

    // The discovery id is what ties the new asset back to the machine that
    // reported itself; without it the agent keeps offering the same device.
    expect(deviceId).toBe(41);
    expect(body.assetNumber).toBe('LAP-2026-0184');
    expect(body.assetCategoryId).toBe(4);
    expect(body.locationId).toBe(2);
  });

  it('Submit_TrimsTheAssetNumber', async () => {
    const register = vi.fn(() => of(undefined));

    const fixture = await render(RegisterDeviceDialog, { api: api({ register }), inputs });

    const component = fixture.componentInstance;

    component['assetNumber'].set('  LAP-2026-0184  ');
    component['categoryId'].set(4);
    component['submit']();

    const [, body] = register.mock.calls[0] as unknown as [number, { assetNumber: string }];

    // A pasted asset number carries whitespace, and "LAP-0184 " never matches
    // "LAP-0184" in a search box afterwards.
    expect(body.assetNumber).toBe('LAP-2026-0184');
  });

  it('Submit_WithNothingFilledIn_SendsNothing', async () => {
    const register = vi.fn(() => of(undefined));

    const fixture = await render(RegisterDeviceDialog, { api: api({ register }), inputs });

    fixture.componentInstance['submit']();

    expect(register).not.toHaveBeenCalled();
  });

  it('Submit_OnSuccess_TellsTheParentAndStopsBusy', async () => {
    const registered = vi.fn();

    const fixture = await render(RegisterDeviceDialog, {
      api: api({ register: () => of(undefined) }),
      inputs,
    });

    const component = fixture.componentInstance;

    component.registered.subscribe(registered);
    component['assetNumber'].set('LAP-2026-0184');
    component['categoryId'].set(4);
    component['submit']();

    expect(registered).toHaveBeenCalledOnce();
    expect(component['submitting']()).toBe(false);
  });

  it('Submit_WhenTheNumberIsAlreadyTaken_StaysOpenAndReEnables', async () => {
    const registered = vi.fn();

    const fixture = await render(RegisterDeviceDialog, {
      api: api({ register: () => apiError(409, 'Asset number LAP-2026-0184 already exists.') }),
      inputs,
    });

    const component = fixture.componentInstance;

    component.registered.subscribe(registered);
    component['assetNumber'].set('LAP-2026-0184');
    component['categoryId'].set(4);
    component['submit']();

    fixture.detectChanges();
    await fixture.whenStable();

    // A duplicate number is the common failure. Closing the dialog would throw
    // away the category and branch the user just picked.
    expect(registered).not.toHaveBeenCalled();
    expect(component['submitting']()).toBe(false);
  });

  it('OnVisibleChange_WhenDismissed_TellsTheParent', async () => {
    const cancelled = vi.fn();

    const fixture = await render(RegisterDeviceDialog, { api: api(), inputs });

    fixture.componentInstance.cancelled.subscribe(cancelled);
    fixture.componentInstance['onVisibleChange'](false);

    // Escape and the close button go through the popup, not through Cancel. The
    // parent still has to drop the dialog or it never reopens.
    expect(cancelled).toHaveBeenCalledOnce();
  });

  it('OnVisibleChange_WhenStillOpen_SaysNothing', async () => {
    const cancelled = vi.fn();

    const fixture = await render(RegisterDeviceDialog, { api: api(), inputs });

    fixture.componentInstance.cancelled.subscribe(cancelled);
    fixture.componentInstance['onVisibleChange'](true);

    expect(cancelled).not.toHaveBeenCalled();
  });

  it('Lists_ComeFromTheServerNotFromTheDevice', async () => {
    const fixture = await render(RegisterDeviceDialog, { api: api(), inputs });

    const component = fixture.componentInstance;

    expect(component['categoryItems']()).toHaveLength(2);
    expect(component['locationItems']()).toHaveLength(1);
  });
});
