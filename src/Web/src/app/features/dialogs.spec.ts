import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { RequestKind, TransferType } from '../core/api/models';
import { apiError } from '../testing/api-stubs';
import { dialogText, open, render } from '../testing/render';

import { AllocateDialog } from './allocations/allocate-dialog';
import { TicketFormDialog } from './service-desk/ticket-form-dialog';
import { TransferFormDialog } from './transfers/transfer-form-dialog';

const EMPLOYEES = [
  {
    id: 9,
    employeeCode: 'EMP-0009',
    fullName: 'Suresh Kumar',
    departmentName: 'IT',
    locationName: 'Bengaluru',
    reportingManagerName: null,
    heldAssetCount: 1,
  },
];

const ASSETS = {
  items: [
    {
      id: 3,
      assetNumber: 'LAP-0003',
      assetName: 'Latitude',
      categoryName: 'Laptop',
      statusName: 'In Stock',
      locationName: 'HO',
      holderName: null,
    },
  ],
  totalCount: 1,
};

/** The field labels showing inside the open dialog's overlay. */
function fieldLabels(): readonly string[] {
  return [...document.querySelectorAll('.field__label')].map((element) =>
    (element.textContent ?? '').trim(),
  );
}

const CATEGORIES = [
  { id: 1, categoryName: 'Hardware', subCategories: [{ id: 10, subCategoryName: 'Laptop' }] },
  { id: 2, categoryName: 'Access', subCategories: [] },
];

/**
 * The three dialogs that write.
 *
 * Grouped because each asks the same shape of question — what does it refuse,
 * what does it send, and what does it do when the server says no — and three
 * near-identical spec files drift apart rather than staying in step.
 */
describe('AllocateDialog', () => {
  const inputs = { assetId: 3, assetNumber: 'LAP-0003', assetName: 'Latitude' };

  it('Submit_WithNoEmployee_RefusesAndSaysWhy', async () => {
    const request = vi.fn(() => of(undefined));

    const fixture = await render(AllocateDialog, {
      api: { allocations: { request }, organization: { employees: EMPLOYEES } },
      inputs,
    });

    fixture.componentInstance['submit']();

    expect(request).not.toHaveBeenCalled();
    expect(fixture.componentInstance['error']()).toContain('Choose who');
  });

  it('Submit_SendsTheAssetAndTheChosenEmployee', async () => {
    const request = vi.fn(() => of(undefined));

    const fixture = await render(AllocateDialog, {
      api: { allocations: { request }, organization: { employees: EMPLOYEES } },
      inputs,
    });

    const component = fixture.componentInstance;

    component['employeeId'].set(9);
    component['submit']();

    const [body] = request.mock.calls[0] as unknown as [{ assetId: number; employeeId: number }];

    expect(body.assetId).toBe(3);
    expect(body.employeeId).toBe(9);
  });

  it('Submit_WhenTheAssetWasTakenFirst_StaysOpenWithTheReason', async () => {
    const fixture = await render(AllocateDialog, {
      api: {
        allocations: { request: () => apiError(409, 'That asset is already allocated.') },
        organization: { employees: EMPLOYEES },
      },
      inputs,
    });

    const component = fixture.componentInstance;

    component['visible'].set(true);
    component['employeeId'].set(9);
    component['submit']();

    fixture.detectChanges();
    await fixture.whenStable();

    // Two people can request the same spare laptop within a second of each
    // other. The loser needs to see why, not a closed dialog.
    expect(component['visible']()).toBe(true);
    expect(component['busy']()).toBe(false);
  });

  it('Submit_WhenTheServerRefuses_ShowsTheServersWordsNotOurs', async () => {
    const fixture = await render(AllocateDialog, {
      api: {
        allocations: { request: () => apiError(409, 'That asset is already allocated.') },
        organization: { employees: EMPLOYEES },
      },
      inputs,
    });

    const component = fixture.componentInstance;

    component['employeeId'].set(9);
    component['submit']();

    fixture.detectChanges();
    await fixture.whenStable();

    expect(component['error']()).toBe('That asset is already allocated.');
  });

  it('SetExpectedReturn_WithNothing_ClearsIt', async () => {
    const fixture = await render(AllocateDialog, {
      api: { allocations: {}, organization: { employees: EMPLOYEES } },
      inputs,
    });

    const component = fixture.componentInstance;

    component['setExpectedReturn'](new Date('2026-12-31'));

    expect(component['expectedReturn']()).not.toBeNull();

    component['setExpectedReturn'](null);

    // An open-ended allocation is normal — most desktops never come back on a
    // date anybody planned.
    expect(component['expectedReturn']()).toBeNull();
  });
});

describe('TicketFormDialog', () => {
  function api(extra: Record<string, unknown> = {}) {
    return { serviceDesk: { categories: CATEGORIES, ...extra }, assets: { list: ASSETS } };
  }

  it('Submit_WithNoSubject_RefusesAndSaysWhy', async () => {
    const create = vi.fn(() => of('TKT-1'));

    const fixture = await render(TicketFormDialog, { api: api({ create }) });

    fixture.componentInstance['submit']();

    expect(create).not.toHaveBeenCalled();
    expect(fixture.componentInstance['error']()).toContain('Describe');
  });

  it('Submit_SendsTheClassificationWhenChosen', async () => {
    const create = vi.fn(() => of('TKT-1'));

    const fixture = await render(TicketFormDialog, { api: api({ create }) });

    const component = fixture.componentInstance;

    component['subject'].set('Laptop will not boot');
    component['selectCategory'](1);
    component['subCategoryId'].set(10);
    component['submit']();

    const [body] = create.mock.calls[0] as unknown as [
      { requestCategoryId: number | null; requestSubCategoryId: number | null },
    ];

    expect(body.requestCategoryId).toBe(1);
    expect(body.requestSubCategoryId).toBe(10);
  });

  it('Submit_WithoutAClassification_StillWorks', async () => {
    const create = vi.fn(() => of('TKT-1'));

    const fixture = await render(TicketFormDialog, { api: api({ create }) });

    const component = fixture.componentInstance;

    component['subject'].set('Laptop will not boot');
    component['submit']();

    const [body] = create.mock.calls[0] as unknown as [{ requestCategoryId: number | null }];

    // Somebody reporting a broken laptop at 8am should not be blocked on
    // picking the right taxonomy.
    expect(body.requestCategoryId).toBeNull();
  });

  it('WhenOpen_ForASupportTicket_ShowsNoAssetPicker', async () => {
    const fixture = await render(TicketFormDialog, { api: api() });

    await open(fixture);

    // A password reset has no asset, and an asset box on that form is a field
    // people feel obliged to fill in with something.
    expect(fieldLabels()).not.toContain('Asset');
  });

  it('WhenOpen_ForAnAssetIssue_ShowsTheAssetPicker', async () => {
    const fixture = await render(TicketFormDialog, { api: api() });

    fixture.componentInstance['kind'].set(RequestKind.AssetIssue);

    await open(fixture);

    // The other half of the same decision: an asset issue with no asset on it
    // is a ticket somebody has to go back and ask about.
    expect(fieldLabels()).toContain('Asset');
  });

  it('WhenOpen_ShowsTheValidationMessageWhereItCanBeRead', async () => {
    const fixture = await render(TicketFormDialog, { api: api() });

    await open(fixture);

    fixture.componentInstance['submit']();

    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    // Setting the signal is not the same as showing it: the message lives in a
    // template branch, and a refusal nobody sees reads as a dead button.
    expect(dialogText()).toContain('Describe the issue or request');
  });

  it('Submit_WhenTheServerRefuses_ShowsTheServersWordsNotOurs', async () => {
    const fixture = await render(TicketFormDialog, {
      api: api({ create: () => apiError(422, 'That subcategory belongs to another category.') }),
    });

    const component = fixture.componentInstance;

    component['subject'].set('Laptop will not boot');
    component['submit']();

    fixture.detectChanges();
    await fixture.whenStable();

    // HttpErrorResponse implements the Error interface without extending the
    // class, so `instanceof Error` is false and reading `Error.message` threw
    // away every refusal the server took the trouble to word.
    expect(component['error']()).toBe('That subcategory belongs to another category.');
  });

  it('SelectCategory_ClearsTheSubcategory', async () => {
    const fixture = await render(TicketFormDialog, { api: api() });

    const component = fixture.componentInstance;

    component['selectCategory'](1);
    component['subCategoryId'].set(10);
    component['selectCategory'](2);

    // Leaving it would post a pair the server rejects: a subcategory from a
    // different category classifies the ticket as two unrelated things at once.
    expect(component['subCategoryId']()).toBeNull();
  });

  it('SubCategories_AreThoseOfTheChosenCategoryOnly', async () => {
    const fixture = await render(TicketFormDialog, { api: api() });

    const component = fixture.componentInstance;

    component['selectCategory'](2);

    expect(component['subCategoryItems']()).toHaveLength(0);

    component['selectCategory'](1);

    expect(component['subCategoryItems']()).toHaveLength(1);
  });
});

describe('TransferFormDialog', () => {
  function api(extra: Record<string, unknown> = {}) {
    return {
      transfers: extra,
      assets: { list: ASSETS },
      organization: { employees: EMPLOYEES, departments: [], locations: [] },
    };
  }

  it('Submit_WithNoAsset_RefusesAndSaysWhy', async () => {
    const create = vi.fn(() => of(undefined));

    const fixture = await render(TransferFormDialog, { api: api({ create }) });

    fixture.componentInstance['submit']();

    expect(create).not.toHaveBeenCalled();
    expect(fixture.componentInstance['error']()).toContain('which asset');
  });

  it('Submit_ForAnEmployeeTransfer_NeedsAnEmployee', async () => {
    const create = vi.fn(() => of(undefined));

    const fixture = await render(TransferFormDialog, { api: api({ create }) });

    const component = fixture.componentInstance;

    component['assetId'].set(3);
    component['transferType'].set('Employee');
    component['submit']();

    // Each type has its own required destination. One generic "pick something"
    // check would let three of the four cases through empty.
    expect(create).not.toHaveBeenCalled();
    expect(fixture.componentInstance['error']()).toContain('employee');
  });

  it('Submit_ForABranchTransfer_NeedsABranch', async () => {
    const create = vi.fn(() => of(undefined));

    const fixture = await render(TransferFormDialog, { api: api({ create }) });

    const component = fixture.componentInstance;

    component['assetId'].set(3);
    component['transferType'].set('Branch');
    component['submit']();

    expect(create).not.toHaveBeenCalled();
    expect(fixture.componentInstance['error']()).toContain('branch');
  });

  it('Submit_ForACostCentreTransfer_NeedsACostCentre', async () => {
    const create = vi.fn(() => of(undefined));

    const fixture = await render(TransferFormDialog, { api: api({ create }) });

    const component = fixture.componentInstance;

    component['assetId'].set(3);
    component['transferType'].set('CostCenter');
    component['submit']();

    expect(create).not.toHaveBeenCalled();
    expect(fixture.componentInstance['error']()).toContain('cost centre');
  });

  it('WhenOpen_ShowsOneDestinationFieldPerTransferType', async () => {
    const fixture = await render(TransferFormDialog, { api: api() });

    const component = fixture.componentInstance;

    // Four destinations on screen at once with three of them blank is a form
    // that trusts the user to know which one it will read.
    for (const [type, label] of [
      [TransferType.Employee, 'employee'],
      [TransferType.Department, 'department'],
      [TransferType.Branch, 'branch'],
      [TransferType.CostCenter, 'cost centre'],
    ] as const) {
      component['transferType'].set(type);

      await open(fixture);

      expect(dialogText().toLowerCase(), `${type} destination`).toContain(label);
    }
  });

  it('Submit_WhenTheServerRefuses_ShowsTheServersWordsNotOurs', async () => {
    const fixture = await render(TransferFormDialog, {
      api: api({ create: () => apiError(409, 'That asset already has a transfer in flight.') }),
    });

    const component = fixture.componentInstance;

    component['assetId'].set(3);
    component['transferType'].set(TransferType.Employee);
    component['toEmployeeId'].set(9);
    component['submit']();

    fixture.detectChanges();
    await fixture.whenStable();

    expect(component['error']()).toBe('That asset already has a transfer in flight.');
  });

  it('Submit_WithAValidEmployeeTransfer_Creates', async () => {
    const create = vi.fn(() => of(undefined));

    const fixture = await render(TransferFormDialog, { api: api({ create }) });

    const component = fixture.componentInstance;

    component['assetId'].set(3);
    component['transferType'].set('Employee');
    component['toEmployeeId'].set(9);
    component['submit']();

    expect(create).toHaveBeenCalledOnce();
  });
});
