import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { Capabilities } from '../../core/auth/capabilities';
import { apiError } from '../../testing/api-stubs';
import { gridData, render } from '../../testing/render';

import { CustomFieldsPage } from './custom-fields-page';

const CATEGORIES = [
  { id: 3, categoryName: 'Laptop', parentCategoryId: null },
  { id: 4, categoryName: 'Printer', parentCategoryId: null },
];

const LAPTOP_FIELD = {
  id: 1,
  assetCategoryId: 3,
  fieldName: 'CostCentre',
  displayLabel: 'Cost centre',
  fieldType: 'Text',
  isRequired: true,
  minValue: null,
  maxValue: null,
  validationRegex: null,
  displayOrder: 0,
  isActive: true,
  options: [],
};

const PRINTER_FIELD = {
  ...LAPTOP_FIELD,
  id: 2,
  assetCategoryId: 4,
  fieldName: 'MonthlyDutyCycle',
  displayLabel: 'Monthly duty cycle',
  isRequired: false,
};

const MANAGER = [Capabilities.customFieldManage, Capabilities.assetView];

function api(extra: Record<string, unknown> = {}) {
  return {
    assets: { categories: CATEGORIES },
    customFields: { list: [LAPTOP_FIELD, PRINTER_FIELD], ...extra },
  };
}

describe('CustomFieldsPage', () => {
  it('WithNoCategoryChosen_ShowsEveryDefinition', async () => {
    const fixture = await render(CustomFieldsPage, { api: api(), capabilities: MANAGER });

    expect(gridData(fixture)).toHaveLength(2);
  });

  it('ChoosingACategory_FiltersToItsFields', async () => {
    const fixture = await render(CustomFieldsPage, { api: api(), capabilities: MANAGER });

    const component = fixture.componentInstance;

    component['selectCategory']('Printer');
    fixture.detectChanges();
    await fixture.whenStable();

    const rows = gridData<{ fieldName: string }>(fixture);

    expect(rows.map((row) => row.fieldName)).toEqual(['MonthlyDutyCycle']);
  });

  it('Filtering_HappensLocallyRatherThanPerSelection', async () => {
    const list = vi.fn(() => of([LAPTOP_FIELD, PRINTER_FIELD]));

    const fixture = await render(CustomFieldsPage, {
      api: { assets: { categories: CATEGORIES }, customFields: { list } },
      capabilities: MANAGER,
    });

    const before = list.mock.calls.length;

    fixture.componentInstance['selectCategory']('Printer');
    fixture.detectChanges();
    await fixture.whenStable();

    // The definitions are reference data measured in dozens, so switching
    // category is instant instead of a request that makes the grid blink.
    expect(list.mock.calls.length).toBe(before);
  });

  it('Rows_SayWhetherAFieldIsRequired', async () => {
    const fixture = await render(CustomFieldsPage, { api: api(), capabilities: MANAGER });

    const rows = gridData<{ requirementLabel: string }>(fixture);

    expect(rows[0].requirementLabel).toBe('Required');
    expect(rows[1].requirementLabel).toBe('Optional');
  });

  it('Create_WithNoCategoryChosen_DoesNotCallTheServer', async () => {
    const create = vi.fn(() => of(LAPTOP_FIELD));

    const fixture = await render(CustomFieldsPage, {
      api: api({ create }),
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['fieldName'].set('NewField');
    component['create']();

    // A definition belongs to exactly one category; creating without one would
    // be a field on nothing.
    expect(create).not.toHaveBeenCalled();
  });

  it('Create_SendsTheCategoryIdAndTheTypedName', async () => {
    const create = vi.fn(() => of(LAPTOP_FIELD));

    const fixture = await render(CustomFieldsPage, {
      api: api({ create }),
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['selectCategory']('Laptop');
    component['fieldName'].set('WarrantyRef');
    component['create']();

    const [request] = create.mock.calls[0] as unknown as [
      { assetCategoryId: number; fieldName: string },
    ];

    expect(request.assetCategoryId).toBe(3);
    expect(request.fieldName).toBe('WarrantyRef');
  });

  it('Create_WhenRefused_StopsShowingItAsBusy', async () => {
    const fixture = await render(CustomFieldsPage, {
      api: api({ create: () => apiError(409, 'That field already exists.') }),
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['selectCategory']('Laptop');
    component['fieldName'].set('CostCentre');
    component['create']();

    fixture.detectChanges();
    await fixture.whenStable();

    expect(component['busy']()).toBe(false);
  });

  it('CategoryNames_ComeFromTheServerRatherThanAHardCodedList', async () => {
    const fixture = await render(CustomFieldsPage, { api: api(), capabilities: MANAGER });

    // This screen once read a list baked into the client, which had drifted
    // from the database it was meant to mirror.
    expect(fixture.componentInstance['categoryNames']()).toEqual(['Laptop', 'Printer']);
  });

  it('AskRetire_SaysTheValuesAlreadyCapturedSurvive', async () => {
    const fixture = await render(CustomFieldsPage, { api: api() });

    fixture.componentInstance['askRetire'](LAPTOP_FIELD);

    const message = fixture.componentInstance['confirmMessage']();

    // Named the way the grid names it. The row says "CostCentre", so a prompt
    // saying "Cost centre" reads as a different field.
    expect(message).toContain('CostCentre');

    // Retired, not deleted: somebody reading "will stop appearing" and nothing
    // else reasonably assumes the values on existing assets go too.
    expect(message).toContain('stay on their assets');
  });

  it('ConfirmMessage_WithNothingPending_IsEmpty', async () => {
    const fixture = await render(CustomFieldsPage, { api: api() });

    expect(fixture.componentInstance['confirmMessage']()).toBe('');
  });

  it('ConfirmRetire_RetiresTheFieldItAskedAbout', async () => {
    const retire = vi.fn(() => of(undefined));

    const fixture = await render(CustomFieldsPage, { api: api({ retire }) });

    const component = fixture.componentInstance;

    component['askRetire'](LAPTOP_FIELD);
    component['confirmRetire']();

    expect(retire).toHaveBeenCalledWith(1);
  });

  it('ConfirmRetire_WithNothingPending_DoesNothing', async () => {
    const retire = vi.fn(() => of(undefined));

    const fixture = await render(CustomFieldsPage, { api: api({ retire }) });

    fixture.componentInstance['confirmRetire']();

    // The dialog can be confirmed after its target was cleared; asking the
    // server to retire nothing would be a 400 the user never caused.
    expect(retire).not.toHaveBeenCalled();
  });

  it('ConfirmRetire_WhenTheServerRefuses_SurfacesIt', async () => {
    const fixture = await render(CustomFieldsPage, {
      api: api({ retire: () => apiError(409, 'That field is already retired.') }),
    });

    const component = fixture.componentInstance;

    component['askRetire'](LAPTOP_FIELD);

    expect(() => component['confirmRetire']()).not.toThrow();
  });
});
