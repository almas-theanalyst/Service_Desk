import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { apiError } from '../../testing/api-stubs';
import { open, render } from '../../testing/render';

import { AssetFormDialog } from './asset-form-dialog';

const CATEGORIES = [
  { id: 3, categoryName: 'Laptop', parentCategoryId: null },
  { id: 4, categoryName: 'Desktop', parentCategoryId: null },
];

const ASSET = {
  id: 42,
  assetNumber: 'LAP-2026-0184',
  assetName: 'Dell Latitude 5440',
  serialNumber: 'SER-9931',
  hostname: 'LT-0184',
  categoryName: 'Laptop',
  statusName: 'In Stock',
  isTerminalStatus: false,
  locationName: 'Head Office',
  holderName: null,
  acquisitionDate: '2025-04-01',
  ageInDays: 400,
  qrCodeValue: 'AMS-42',
  sapAssetNumber: null,
  remarks: 'Spare',
  make: 'Dell',
  model: 'Latitude 5440',
  processor: null,
  memoryGb: 16,
  storageGb: 512,
  operatingSystem: 'Windows 11',
  antivirus: null,
  purchaseCost: 84000,
  warrantyEndDate: null,
  customValues: {},
  timeline: [],
  rowVersion: 'AAAAAAAAB9E=',
};

function api(extra: Record<string, unknown> = {}) {
  return { assets: { categories: CATEGORIES, ...extra }, customFields: { list: [] } };
}

describe('AssetFormDialog', () => {
  it('WithNoAsset_IsInCreateMode', async () => {
    const fixture = await render(AssetFormDialog, { api: api() });

    expect(fixture.componentInstance['editing']()).toBe(false);
  });

  it('WithAnAsset_PrefillsTheFormBeforeItIsSeen', async () => {
    const fixture = await render(AssetFormDialog, { api: api() });

    fixture.componentRef.setInput('asset', ASSET);
    fixture.detectChanges();
    await fixture.whenStable();

    const component = fixture.componentInstance;

    // A form that fills in after it is visible reads as a flicker, and somebody
    // who types fast can lose an edit to it.
    expect(component['editing']()).toBe(true);
    expect(component['assetNumber']()).toBe('LAP-2026-0184');
    expect(component['assetName']()).toBe('Dell Latitude 5440');
    expect(component['serialNumber']()).toBe('SER-9931');
  });

  it('Save_InEditMode_SendsTheRowVersionItWasReadWith', async () => {
    const update = vi.fn(() => of(undefined));

    const fixture = await render(AssetFormDialog, { api: api({ update }) });

    fixture.componentRef.setInput('asset', ASSET);
    fixture.detectChanges();
    await fixture.whenStable();

    const component = fixture.componentInstance;

    component['categoryId'].set(3);
    component['assetName'].set('Dell Latitude 5440 (spare)');
    component['submit']();

    expect(update).toHaveBeenCalledOnce();

    const [assetId, request] = update.mock.calls[0] as unknown as [
      number,
      { rowVersion: string | null; assetName: string },
    ];

    expect(assetId).toBe(42);
    expect(request.assetName).toBe('Dell Latitude 5440 (spare)');

    // Without it the server cannot tell a fresh edit from one made against a
    // copy somebody else has already changed.
    expect(request.rowVersion).toBe('AAAAAAAAB9E=');
  });

  it('Save_InEditMode_DoesNotCreateASecondAsset', async () => {
    const create = vi.fn(() => of({ id: 1 }));
    const update = vi.fn(() => of(undefined));

    const fixture = await render(AssetFormDialog, { api: api({ create, update }) });

    fixture.componentRef.setInput('asset', ASSET);
    fixture.detectChanges();
    await fixture.whenStable();

    fixture.componentInstance['categoryId'].set(3);
    fixture.componentInstance['submit']();

    expect(update).toHaveBeenCalledOnce();
    expect(create).not.toHaveBeenCalled();
  });

  it('Save_WhenTheRowVersionIsStale_AsksForAReloadRatherThanRetrying', async () => {
    const fixture = await render(AssetFormDialog, {
      api: api({ update: () => apiError(409, 'The asset changed.') }),
    });

    fixture.componentRef.setInput('asset', ASSET);
    fixture.componentInstance['visible'].set(true);
    fixture.detectChanges();
    await fixture.whenStable();

    const component = fixture.componentInstance;

    component['categoryId'].set(3);
    component['submit']();

    fixture.detectChanges();
    await fixture.whenStable();

    // Retrying with the same stale version would fail identically, so the only
    // honest instruction is to go and look at their version. The dialog stays
    // open so the typing is not lost along with the explanation.
    expect(component['error']()).toContain('Somebody else changed this asset');
    expect(component['visible']()).toBe(true);
    expect(component['busy']()).toBe(false);
  });

  it('Save_WhenTheServerFailsForAnotherReason_SaysSoWithoutBlamingConcurrency', async () => {
    const fixture = await render(AssetFormDialog, {
      api: api({ update: () => apiError(500, 'Boom') }),
    });

    fixture.componentRef.setInput('asset', ASSET);
    fixture.detectChanges();
    await fixture.whenStable();

    const component = fixture.componentInstance;

    component['categoryId'].set(3);
    component['submit']();

    fixture.detectChanges();
    await fixture.whenStable();

    expect(component['error']()).toBe('The asset could not be saved.');
  });

  it('Save_OnSuccess_ClosesTheDialog', async () => {
    const fixture = await render(AssetFormDialog, {
      api: api({ update: () => of(undefined) }),
    });

    fixture.componentRef.setInput('asset', ASSET);
    fixture.componentInstance['visible'].set(true);
    fixture.detectChanges();
    await fixture.whenStable();

    const component = fixture.componentInstance;

    component['categoryId'].set(3);
    component['submit']();

    fixture.detectChanges();
    await fixture.whenStable();

    expect(component['visible']()).toBe(false);
  });

  it('Submit_WithNoCategory_RefusesAndSaysWhy', async () => {
    const create = vi.fn(() => of({ id: 1 }));

    const fixture = await render(AssetFormDialog, { api: api({ create }) });

    const component = fixture.componentInstance;

    component['assetNumber'].set('LAP-0001');
    component['assetName'].set('A laptop');
    component['submit']();

    expect(component['error']()).toBe('Pick a category.');
    expect(create).not.toHaveBeenCalled();
  });

  it('Submit_WithNoAssetNumber_RefusesAndSaysWhy', async () => {
    const create = vi.fn(() => of({ id: 1 }));

    const fixture = await render(AssetFormDialog, { api: api({ create }) });

    const component = fixture.componentInstance;

    component['assetName'].set('A laptop');
    component['categoryId'].set(3);
    component['submit']();

    expect(component['error']()).toBe('Asset number is required.');
    expect(create).not.toHaveBeenCalled();
  });

  it('WhenOpen_RendersAControlPerCustomFieldType', async () => {
    const fields = [
      { id: 1, assetCategoryId: 3, fieldName: 'Cost centre', displayLabel: 'Cost centre', fieldType: 'Text', isRequired: true, minValue: null, maxValue: null, validationRegex: null, displayOrder: 1, isActive: true, options: [] },
      { id: 2, assetCategoryId: 3, fieldName: 'Seats', displayLabel: 'Seats', fieldType: 'Number', isRequired: false, minValue: null, maxValue: null, validationRegex: null, displayOrder: 2, isActive: true, options: [] },
      { id: 3, assetCategoryId: 3, fieldName: 'Utilisation', displayLabel: 'Utilisation', fieldType: 'Percentage', isRequired: false, minValue: null, maxValue: null, validationRegex: null, displayOrder: 3, isActive: true, options: [] },
      { id: 4, assetCategoryId: 3, fieldName: 'Encrypted', displayLabel: 'Encrypted', fieldType: 'Boolean', isRequired: false, minValue: null, maxValue: null, validationRegex: null, displayOrder: 4, isActive: true, options: [] },
    ];

    const fixture = await render(AssetFormDialog, {
      api: { assets: { categories: CATEGORIES }, customFields: { list: fields } },
    });

    fixture.componentInstance['categoryId'].set(3);

    await open(fixture);

    const labels = [...document.querySelectorAll('.field__label')].map((element) =>
      (element.textContent ?? '').replace(/\s+/g, ' ').trim(),
    );

    // A percentage typed into a text box and a boolean typed into one are both
    // values the server rejects at save time rather than at entry time.
    expect(labels).toContain('Seats');
    expect(labels).toContain('Utilisation');
    expect(labels).toContain('Encrypted');
    expect(labels).toContain('Cost centre required');
    expect(document.querySelectorAll('.custom dx-number-box').length).toBe(2);
    expect(document.querySelectorAll('.custom dx-check-box').length).toBe(1);
  });

  it('WhenOpen_WithNoCustomFieldsForTheCategory_ShowsNoExtraSection', async () => {
    const fixture = await render(AssetFormDialog, {
      api: {
        assets: { categories: CATEGORIES },
        customFields: {
          list: [
            { id: 9, assetCategoryId: 4, fieldName: 'Warranty tier', displayLabel: 'Warranty tier', fieldType: 'Text', isRequired: false, minValue: null, maxValue: null, validationRegex: null, displayOrder: 1, isActive: true, options: [] },
          ],
        },
      },
    });

    fixture.componentInstance['categoryId'].set(3);

    await open(fixture);

    // The fields belong to a different category. An empty "Laptop details"
    // heading with nothing under it reads as a screen still loading.
    expect(document.querySelector('.custom')).toBeNull();
  });

  it('Create_SendsTheCategoryIdRatherThanItsName', async () => {
    const create = vi.fn(() => of({ id: 1 }));

    const fixture = await render(AssetFormDialog, { api: api({ create }) });

    const component = fixture.componentInstance;

    component['assetNumber'].set('LAP-0001');
    component['assetName'].set('A laptop');
    component['categoryId'].set(4);
    component['submit']();

    const [request] = create.mock.calls[0] as unknown as [{ assetCategoryId: number }];

    // The register once sent categoryName, which the server has no field for.
    expect(request.assetCategoryId).toBe(4);
  });

  it('WhenOpen_MarksTheFieldsThatBlockSubmissionBeforeTheUserFindsOut', async () => {
    const fixture = await render(AssetFormDialog, { api: api() });

    await open(fixture);

    const labels = [...document.querySelectorAll('.field__label')].map((element) =>
      (element.textContent ?? '').replace(/\s+/g, ' ').trim(),
    );

    // submit() refuses without either of these. The dialog already marked its
    // custom fields as required and left the two built-in ones unmarked, so
    // somebody filled the form and learned which mattered only on refusal.
    expect(labels).toContain('Asset number required');
    expect(labels).toContain('Asset name required');
  });

  it('WhenOpen_DoesNotMarkTheOptionalFields', async () => {
    const fixture = await render(AssetFormDialog, { api: api() });

    await open(fixture);

    const labels = [...document.querySelectorAll('.field__label')].map((element) =>
      (element.textContent ?? '').replace(/\s+/g, ' ').trim(),
    );

    // Marking everything marks nothing. A serial number is genuinely optional —
    // plenty of kit arrives before anybody records one.
    expect(labels).toContain('Serial number');
    expect(labels).toContain('Category');
  });
});
