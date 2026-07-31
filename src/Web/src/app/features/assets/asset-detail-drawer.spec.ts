import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { Capabilities } from '../../core/auth/capabilities';
import { apiError } from '../../testing/api-stubs';
import { render } from '../../testing/render';

import { AssetDetailDrawer } from './asset-detail-drawer';

function detail(overrides: Record<string, unknown> = {}) {
  return {
    id: 3,
    assetNumber: 'LAP-0003',
    assetName: 'Latitude 5440',
    serialNumber: 'JH9K2L3',
    hostname: 'BLR-LAP-0003',
    categoryName: 'Laptop',
    statusName: 'In Stock',
    isTerminalStatus: false,
    locationName: 'Bengaluru',
    holderName: null,
    acquisitionDate: '2025-04-01',
    ageInDays: 486,
    qrCodeValue: 'LAP-0003',
    sapAssetNumber: null,
    remarks: null,
    make: 'Dell',
    model: 'Latitude 5440',
    processor: 'Core i7',
    memoryGb: 16,
    storageGb: 512,
    operatingSystem: 'Windows 11 Pro',
    antivirus: 'Defender',
    purchaseCost: 82000,
    warrantyEndDate: '2028-04-01',
    customValues: {},
    timeline: [
      { occurredOnUtc: '2026-06-01T09:00:00Z', eventType: 'Allocated', description: 'To Suresh' },
    ],
    rowVersion: null,
    ...overrides,
  };
}

const RETURN_REQUESTED = {
  id: 21,
  assetId: 3,
  assetNumber: 'LAP-0003',
  assetName: 'Latitude 5440',
  employeeName: 'Suresh Kumar',
  allocatedOnUtc: '2026-06-01T09:00:00Z',
  expectedReturnDate: null,
  status: 'ReturnRequested',
  isOverdue: false,
};

function api(asset: Record<string, unknown>, extra: Record<string, unknown> = {}) {
  return {
    assets: { get: asset, ...extra },
    allocations: { list: [], ...((extra['allocations'] as object) ?? {}) },
  };
}

const inputs = { assetId: 3 };

/**
 * The drawer that decides which actions an asset is even offered.
 *
 * Every one of these is a capability check plus a state check, mirroring what
 * the server enforces. Getting either half wrong shows a button that comes back
 * 403 or 409 — which reads as the system being broken rather than as the action
 * not being available.
 */
describe('AssetDetailDrawer', () => {
  it('Events_ComeWithTheDetailRatherThanASecondCall', async () => {
    const fixture = await render(AssetDetailDrawer, { api: api(detail()), inputs });

    // There is no separate timeline endpoint and there should not be: the
    // drawer always shows both.
    expect(fixture.componentInstance['events']()).toHaveLength(1);
  });

  it('CanAllocate_ForAnInStockAssetWithTheCapability_IsTrue', async () => {
    const fixture = await render(AssetDetailDrawer, {
      api: api(detail()),
      capabilities: [Capabilities.allocationApprove],
      inputs,
    });

    expect(fixture.componentInstance['canAllocate']()).toBe(true);
  });

  it('CanAllocate_ForAnAlreadyAllocatedAsset_IsFalse', async () => {
    const fixture = await render(AssetDetailDrawer, {
      api: api(detail({ statusName: 'Allocated', holderName: 'Suresh Kumar' })),
      capabilities: [Capabilities.allocationApprove],
      inputs,
    });

    // Two people holding one laptop is the thing the register exists to
    // prevent.
    expect(fixture.componentInstance['canAllocate']()).toBe(false);
  });

  it('CanAllocate_WithoutTheCapability_IsFalse', async () => {
    const fixture = await render(AssetDetailDrawer, {
      api: api(detail()),
      capabilities: [],
      inputs,
    });

    expect(fixture.componentInstance['canAllocate']()).toBe(false);
  });

  it('CanScrap_ForAnAllocatedAsset_IsFalse', async () => {
    const fixture = await render(AssetDetailDrawer, {
      api: api(detail({ statusName: 'Allocated' })),
      capabilities: [Capabilities.assetScrap],
      inputs,
    });

    // Scrapping kit somebody is still using loses the trail to whoever has it.
    expect(fixture.componentInstance['canScrap']()).toBe(false);
  });

  it('CanScrap_ForAnAlreadyScrappedAsset_IsFalse', async () => {
    const fixture = await render(AssetDetailDrawer, {
      api: api(detail({ statusName: 'Scrapped', isTerminalStatus: true })),
      capabilities: [Capabilities.assetScrap],
      inputs,
    });

    expect(fixture.componentInstance['canScrap']()).toBe(false);
  });

  it('CanScrap_ForAnInStockAssetWithTheCapability_IsTrue', async () => {
    const fixture = await render(AssetDetailDrawer, {
      api: api(detail()),
      capabilities: [Capabilities.assetScrap],
      inputs,
    });

    expect(fixture.componentInstance['canScrap']()).toBe(true);
  });

  it('CanEdit_ForAScrappedAsset_IsStillTrue', async () => {
    const fixture = await render(AssetDetailDrawer, {
      api: api(detail({ statusName: 'Scrapped', isTerminalStatus: true })),
      capabilities: [Capabilities.assetEdit],
      inputs,
    });

    // Unlike scrap, this is capability-only: correcting a mistyped name on a
    // scrapped asset keeps the register truthful about what it used to hold.
    expect(fixture.componentInstance['canEdit']()).toBe(true);
  });

  it('ReturnableAllocation_FindsTheOneAskedToBeHandedBack', async () => {
    const fixture = await render(AssetDetailDrawer, {
      api: {
        assets: { get: detail({ statusName: 'Allocated', holderName: 'Suresh Kumar' }) },
        allocations: { list: [RETURN_REQUESTED] },
      },
      capabilities: [Capabilities.allocationApprove],
      inputs,
    });

    expect(fixture.componentInstance['returnableAllocationId']()).toBe(21);
  });

  it('ReturnableAllocation_IgnoresAnotherAssetsReturn', async () => {
    const fixture = await render(AssetDetailDrawer, {
      api: {
        assets: { get: detail() },
        allocations: { list: [{ ...RETURN_REQUESTED, assetId: 99 }] },
      },
      capabilities: [Capabilities.allocationApprove],
      inputs,
    });

    // The list is every open allocation, not this asset's. Matching on status
    // alone would offer to receive a machine that is somewhere else entirely.
    expect(fixture.componentInstance['returnableAllocationId']()).toBeNull();
  });

  it('ReturnableAllocation_IgnoresAnAllocationNobodyAskedToReturn', async () => {
    const fixture = await render(AssetDetailDrawer, {
      api: {
        assets: { get: detail() },
        allocations: { list: [{ ...RETURN_REQUESTED, status: 'Active' }] },
      },
      capabilities: [Capabilities.allocationApprove],
      inputs,
    });

    expect(fixture.componentInstance['returnableAllocationId']()).toBeNull();
  });

  it('ReturnableAllocation_WithoutTheCapability_IsNull', async () => {
    const fixture = await render(AssetDetailDrawer, {
      api: {
        assets: { get: detail() },
        allocations: { list: [RETURN_REQUESTED] },
      },
      capabilities: [],
      inputs,
    });

    expect(fixture.componentInstance['returnableAllocationId']()).toBeNull();
  });

  it('ScrapMessage_NamesTheAssetAndWhatSurvives', async () => {
    const fixture = await render(AssetDetailDrawer, { api: api(detail()), inputs });

    const message = fixture.componentInstance['scrapMessage']();

    // A confirm prompt that does not name the asset is a prompt somebody
    // confirms on the wrong row.
    expect(message).toContain('LAP-0003');
    expect(message).toContain('timeline');
  });

  it('Scrap_SendsAReasonBecauseTheServerRequiresOne', async () => {
    const scrap = vi.fn(() => of(undefined));

    const fixture = await render(AssetDetailDrawer, {
      api: api(detail(), { scrap }),
      capabilities: [Capabilities.assetScrap],
      inputs,
    });

    fixture.componentInstance['scrap'](3);

    const [assetId, reason] = scrap.mock.calls[0] as unknown as [number, string];

    // A scrapped asset with no stated cause is the row an auditor asks about
    // first.
    expect(assetId).toBe(3);
    expect(reason.length).toBeGreaterThan(0);
  });

  it('Scrap_WhenTheServerRefuses_DoesNotThrow', async () => {
    const fixture = await render(AssetDetailDrawer, {
      api: api(detail(), { scrap: () => apiError(409, 'That asset is allocated.') }),
      capabilities: [Capabilities.assetScrap],
      inputs,
    });

    expect(() => fixture.componentInstance['scrap'](3)).not.toThrow();

    fixture.detectChanges();
    await fixture.whenStable();
  });

  it('Receive_AsksForThatAllocationBack', async () => {
    const receiveReturn = vi.fn(() => of(undefined));

    const fixture = await render(AssetDetailDrawer, {
      api: {
        assets: { get: detail({ statusName: 'Allocated' }) },
        allocations: { list: [RETURN_REQUESTED], receiveReturn },
      },
      capabilities: [Capabilities.allocationApprove],
      inputs,
    });

    fixture.componentInstance['receive'](21);

    expect(receiveReturn).toHaveBeenCalledWith(21);
  });

  it('Reload_TellsTheParentSomethingChanged', async () => {
    const changed = vi.fn();

    const fixture = await render(AssetDetailDrawer, { api: api(detail()), inputs });

    fixture.componentInstance.changed.subscribe(changed);
    fixture.componentInstance['reload']();

    // The register behind the drawer holds the same row. Leaving it stale shows
    // a status that contradicts the drawer sitting on top of it.
    expect(changed).toHaveBeenCalledOnce();
  });
});
