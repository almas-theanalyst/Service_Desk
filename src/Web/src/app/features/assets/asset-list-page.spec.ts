import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { Capabilities } from '../../core/auth/capabilities';
import { gridData, render } from '../../testing/render';

import { AssetListPage } from './asset-list-page';

const ITEMS = [
  {
    id: 1,
    assetNumber: 'LAP-0001',
    assetName: 'Latitude 5440',
    categoryName: 'Laptop',
    statusName: 'In Stock',
    locationName: 'Head Office',
    holderName: null,
  },
  {
    id: 2,
    assetNumber: 'LAP-0002',
    assetName: 'ThinkPad',
    categoryName: 'Laptop',
    statusName: 'Allocated',
    locationName: 'Bengaluru',
    holderName: 'Suresh Kumar',
  },
];

const PAGE = { items: ITEMS, totalCount: 2 };

const EDITOR = [Capabilities.assetView, Capabilities.assetEdit];

describe('AssetListPage', () => {
  it('WithAssets_PutsThemInTheGrid', async () => {
    const fixture = await render(AssetListPage, {
      api: { assets: { list: PAGE } },
      capabilities: EDITOR,
    });

    const rows = gridData<{ assetNumber: string }>(fixture);

    expect(rows.map((row) => row.assetNumber)).toEqual(['LAP-0001', 'LAP-0002']);
  });

  it('CountLabel_ReportsTheServersTotalNotThePageSize', async () => {
    const fixture = await render(AssetListPage, {
      api: { assets: { list: { items: ITEMS, totalCount: 214 } } },
      capabilities: EDITOR,
    });

    // The grid holds a page; the register holds 214. Showing the page size
    // would tell somebody their estate shrank when they filtered.
    expect(fixture.componentInstance['countLabel']()).toContain('214');
  });

  it('StatusFilter_AsksTheServerRatherThanFilteringThePage', async () => {
    const list = vi.fn(() => of(PAGE));

    const fixture = await render(AssetListPage, {
      api: { assets: { list } },
      capabilities: EDITOR,
    });

    fixture.componentInstance['status'].set('Allocated');
    fixture.detectChanges();
    await fixture.whenStable();

    // Filtering the fetched page would search one page of a paged register and
    // confidently report nothing found.
    const lastCall = list.mock.calls.at(-1) as unknown as [{ status?: string }];

    expect(lastCall[0].status).toBe('Allocated');
  });

  it('StatusFilter_OnAll_SendsNoStatusAtAll', async () => {
    const list = vi.fn(() => of(PAGE));

    await render(AssetListPage, {
      api: { assets: { list } },
      capabilities: EDITOR,
    });

    const firstCall = list.mock.calls[0] as unknown as [{ status?: string }];

    // "All" is the absence of a filter, not a status the server knows.
    expect(firstCall[0].status).toBeUndefined();
  });

  it('WithoutAssetEdit_OffersNoRegisterButton', async () => {
    const fixture = await render(AssetListPage, {
      api: { assets: { list: PAGE } },
      capabilities: [Capabilities.assetView],
    });

    expect(fixture.componentInstance['canCreate']()).toBe(false);
  });

  it('WithAssetEdit_OffersTheRegisterButton', async () => {
    const fixture = await render(AssetListPage, {
      api: { assets: { list: PAGE } },
      capabilities: EDITOR,
    });

    expect(fixture.componentInstance['canCreate']()).toBe(true);
  });

  it('WithNoAssets_ShowsAnEmptyGridRatherThanFailing', async () => {
    const fixture = await render(AssetListPage, {
      api: { assets: { list: { items: [], totalCount: 0 } } },
      capabilities: EDITOR,
    });

    expect(gridData(fixture)).toEqual([]);
  });

  it('Select_OpensTheDrawerForThatAsset', async () => {
    const fixture = await render(AssetListPage, {
      api: { assets: { list: PAGE, get: { ...ITEMS[0], timeline: [], customValues: {} } } },
      capabilities: EDITOR,
    });

    const component = fixture.componentInstance;

    component['select'](ITEMS[1] as never);

    // The drawer loads by id rather than reusing the row: the list row carries
    // seven fields and the drawer shows thirty.
    expect(component['selectedId']()).toBe(2);
  });

  it('Search_WithNoQueryInTheUrl_IsEmpty', async () => {
    const fixture = await render(AssetListPage, {
      api: { assets: { list: PAGE } },
      capabilities: EDITOR,
    });

    // Empty is not the same as absent: an empty term must not be sent, or the
    // server filters on "" and returns nothing.
    expect(fixture.componentInstance['search']()).toBe('');
  });
});
