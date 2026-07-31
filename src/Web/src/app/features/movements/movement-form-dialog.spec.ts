import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { apiError } from '../../testing/api-stubs';
import { dialogText, open, render } from '../../testing/render';

import { MovementFormDialog } from './movement-form-dialog';

const ASSETS = {
  items: [
    { id: 7, assetNumber: 'LAP-0007', assetName: 'Latitude', categoryName: 'Laptop', statusName: 'In Stock', locationName: 'HO', holderName: null },
  ],
  totalCount: 1,
};

const LOCATIONS = [
  { id: 1, locationCode: 'HO', locationName: 'Head Office', isHeadOffice: true, isActive: true },
  { id: 2, locationCode: 'BLR', locationName: 'Bengaluru', isHeadOffice: false, isActive: true },
];

function api(extra: Record<string, unknown> = {}) {
  return {
    assets: { list: ASSETS },
    organization: { locations: LOCATIONS },
    movements: extra,
  };
}

describe('MovementFormDialog', () => {
  it('WithNothingChosen_KeepsDespatchDisabled', async () => {
    const fixture = await render(MovementFormDialog, { api: api() });

    expect(fixture.componentInstance['canSubmit']()).toBe(false);
  });

  it('WithAssetAndDestination_AllowsDespatch', async () => {
    const fixture = await render(MovementFormDialog, { api: api() });

    const component = fixture.componentInstance;

    component['assetId'].set(7);
    component['toLocationId'].set(2);

    expect(component['canSubmit']()).toBe(true);
  });

  it('Submit_SendsTheAssetDestinationAndKind', async () => {
    const create = vi.fn(() => of({ id: 1, movementNumber: 'MOV-1' }));

    const fixture = await render(MovementFormDialog, { api: api({ create }) });

    const component = fixture.componentInstance;

    component['assetId'].set(7);
    component['toLocationId'].set(2);
    component['submit']();

    const [request] = create.mock.calls[0] as unknown as [
      { assetId: number; toLocationId: number; movementType: string },
    ];

    expect(request.assetId).toBe(7);
    expect(request.toLocationId).toBe(2);
    expect(request.movementType).toBe('Transfer');
  });

  it('Submit_WithBlankCourierFields_SendsNullRatherThanEmptyStrings', async () => {
    const create = vi.fn(() => of({ id: 1, movementNumber: 'MOV-1' }));

    const fixture = await render(MovementFormDialog, { api: api({ create }) });

    const component = fixture.componentInstance;

    component['assetId'].set(7);
    component['toLocationId'].set(2);
    component['submit']();

    const [request] = create.mock.calls[0] as unknown as [
      { courierName: string | null; trackingNumber: string | null },
    ];

    // A movement between two floors has no courier. Storing "" makes a later
    // "which shipments had no tracking" query miss them.
    expect(request.courierName).toBeNull();
    expect(request.trackingNumber).toBeNull();
  });

  it('Submit_OnSuccess_ClosesAndClearsTheForm', async () => {
    const fixture = await render(MovementFormDialog, {
      api: api({ create: () => of({ id: 1, movementNumber: 'MOV-1' }) }),
    });

    const component = fixture.componentInstance;

    component['visible'].set(true);
    component['assetId'].set(7);
    component['toLocationId'].set(2);
    component['courierName'].set('Blue Dart');
    component['submit']();

    fixture.detectChanges();
    await fixture.whenStable();

    expect(component['visible']()).toBe(false);

    // Cleared, so the next despatch does not inherit the last one's courier.
    expect(component['assetId']()).toBeNull();
    expect(component['courierName']()).toBe('');
  });

  it('Submit_WhenTheServerRefuses_StaysOpenAndSaysWhy', async () => {
    const fixture = await render(MovementFormDialog, {
      api: api({ create: () => apiError(409, 'That asset is already in transit.') }),
    });

    const component = fixture.componentInstance;

    component['visible'].set(true);
    component['assetId'].set(7);
    component['toLocationId'].set(2);
    component['submit']();

    fixture.detectChanges();
    await fixture.whenStable();

    expect(component['visible']()).toBe(true);
    expect(component['busy']()).toBe(false);
    expect(component['error']()).not.toBeNull();
  });

  it('AssetList_OffersOnlyInStockAssets', async () => {
    const list = vi.fn(() => of(ASSETS));

    await render(MovementFormDialog, {
      api: { assets: { list }, organization: { locations: LOCATIONS }, movements: {} },
    });

    // Despatching something a person is holding would put it in two places, and
    // the server refuses it anyway.
    expect(list).toHaveBeenCalledWith({ status: 'In Stock', take: 200 });
  });

  it('Submit_WithNothingChosen_DoesNotCallTheServer', async () => {
    const create = vi.fn(() => of({ id: 1, movementNumber: 'MOV-1' }));

    const fixture = await render(MovementFormDialog, { api: api({ create }) });

    fixture.componentInstance['submit']();

    expect(create).not.toHaveBeenCalled();
  });

  it('WhenOpen_AsksForEverythingAShipmentNeedsToBeTraced', async () => {
    const fixture = await render(MovementFormDialog, { api: api() });

    await open(fixture);

    const labels = [...document.querySelectorAll('.field__label')].map((element) =>
      (element.textContent ?? '').trim(),
    );

    // Courier and tracking are what somebody at the receiving branch has to
    // quote when a box does not arrive; a movement recorded without them can
    // only be chased by asking whoever despatched it.
    expect(labels).toEqual([
      'Asset',
      'Kind',
      'Destination',
      'Courier',
      'Tracking number',
      'Challan number',
    ]);
  });

  it('WhenOpen_AndTheServerRefuses_ShowsTheReasonWhereItCanBeRead', async () => {
    const fixture = await render(MovementFormDialog, {
      api: api({ create: () => apiError(409, 'That asset is already in transit.') }),
    });

    await open(fixture);

    const component = fixture.componentInstance;

    component['assetId'].set(7);
    component['toLocationId'].set(2);
    component['submit']();

    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    // The message lives in a template branch, so setting the signal proves
    // nothing about whether anybody reads it. An empty submit cannot be used to
    // show this: the button is disabled until there is something to send.
    // The server words its refusals carefully, and each is the difference
    // between somebody fixing their input and somebody raising a ticket. They
    // arrive as problem details on an HttpErrorResponse, which is not an Error
    // — so reading Error.message threw every one of them away.
    expect(dialogText()).toContain('already in transit');
  });
});
