import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { apiError } from '../../testing/api-stubs';
import { dialogText, open, render } from '../../testing/render';

import { ContractFormDialog } from './contract-form-dialog';

const DETAIL = {
  id: 1,
  contractNumber: 'CON-2026-04',
  contractName: 'Laptop AMC 2026',
  contractType: 'AMC',
  vendorName: 'Dell India',
  startDate: '2026-01-01',
  endDate: '2026-12-31',
  contractValue: 480000,
  licensedSeats: null,
  autoRenew: false,
  renewalCount: 1,
  remarks: null,
  coveredAssets: [],
  rowVersion: 'AAAAAAAAC9E=',
};

function api(extra: Record<string, unknown> = {}) {
  return { contracts: { get: DETAIL, ...extra }, organization: { vendors: [] } };
}

describe('ContractFormDialog', () => {
  it('WithNoContractId_IsInCreateMode', async () => {
    const fixture = await render(ContractFormDialog, { api: api() });

    expect(fixture.componentInstance['editing']()).toBe(false);
  });

  it('WithAContractId_ReadsTheCurrentValuesRatherThanTheListRow', async () => {
    const get = vi.fn(() => of(DETAIL));

    const fixture = await render(ContractFormDialog, {
      api: { contracts: { get }, organization: { vendors: [] } },
      inputs: { contractId: 1 },
    });

    // Fresh, because the list row carries no rowVersion and may have been on
    // screen for a while.
    expect(get).toHaveBeenCalledWith(1);
    expect(fixture.componentInstance['contractName']()).toBe('Laptop AMC 2026');
    expect(fixture.componentInstance['editing']()).toBe(true);
  });

  it('Save_InEditMode_SendsTheRowVersion', async () => {
    const update = vi.fn(() => of(undefined));

    const fixture = await render(ContractFormDialog, {
      api: api({ update }),
      inputs: { contractId: 1 },
    });

    fixture.componentInstance['submit']();

    expect(update).toHaveBeenCalledOnce();

    const [contractId, request] = update.mock.calls[0] as unknown as [
      number,
      { rowVersion: string | null },
    ];

    expect(contractId).toBe(1);
    expect(request.rowVersion).toBe('AAAAAAAAC9E=');
  });

  it('Save_InEditMode_DoesNotCreateASecondContract', async () => {
    const create = vi.fn(() => of(undefined));
    const update = vi.fn(() => of(undefined));

    const fixture = await render(ContractFormDialog, {
      api: api({ create, update }),
      inputs: { contractId: 1 },
    });

    fixture.componentInstance['submit']();

    expect(update).toHaveBeenCalledOnce();
    expect(create).not.toHaveBeenCalled();
  });

  it('Save_WhenTheRowVersionIsStale_AsksForAReload', async () => {
    const fixture = await render(ContractFormDialog, {
      api: api({ update: () => apiError(409, 'Changed.') }),
      inputs: { contractId: 1 },
    });

    const component = fixture.componentInstance;

    component['visible'].set(true);
    component['submit']();

    fixture.detectChanges();
    await fixture.whenStable();

    expect(component['error']()).toContain('Somebody else changed this contract');
    expect(component['visible']()).toBe(true);
  });

  it('Save_OnAnotherFailure_DoesNotBlameConcurrency', async () => {
    const fixture = await render(ContractFormDialog, {
      api: api({ update: () => apiError(500, 'Boom') }),
      inputs: { contractId: 1 },
    });

    fixture.componentInstance['submit']();

    fixture.detectChanges();
    await fixture.whenStable();

    expect(fixture.componentInstance['error']()).toBe('The contract could not be saved.');
  });

  it('Save_OnSuccess_ClosesTheDialog', async () => {
    const fixture = await render(ContractFormDialog, {
      api: api({ update: () => of(undefined) }),
      inputs: { contractId: 1 },
    });

    const component = fixture.componentInstance;

    component['visible'].set(true);
    component['submit']();

    fixture.detectChanges();
    await fixture.whenStable();

    expect(component['visible']()).toBe(false);
  });

  it('Title_SaysWhichJobItIsDoing', async () => {
    const creating = await render(ContractFormDialog, { api: api() });

    expect(creating.componentInstance['editing']()).toBe(false);

    const editing = await render(ContractFormDialog, {
      api: api(),
      inputs: { contractId: 1 },
    });

    expect(editing.componentInstance['editing']()).toBe(true);
  });

  it('WhenOpen_AsksForTheDatesAndTheValue', async () => {
    const fixture = await render(ContractFormDialog, { api: api() });

    await open(fixture);

    const labels = [...document.querySelectorAll('.field__label')].map((element) =>
      (element.textContent ?? '').trim(),
    );

    // Both dates, because a contract with only an end date cannot be reported
    // on for the period it actually covered.
    expect(labels).toContain('Start date');
    expect(labels).toContain('End date');
    expect(labels).toContain('Contract value');
  });

  it('WhenOpen_ShowsTheRefusalWhereItCanBeRead', async () => {
    const fixture = await render(ContractFormDialog, { api: api() });

    await open(fixture);

    fixture.componentInstance['submit']();

    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(document.querySelector('[role="alert"]')).not.toBeNull();
    expect(dialogText().length).toBeGreaterThan(0);
  });

  it('Create_WithNoNumberOrName_RefusesAndSaysWhichFieldsMatter', async () => {
    const create = vi.fn(() => of(undefined));

    const fixture = await render(ContractFormDialog, { api: api({ create }) });

    fixture.componentInstance['submit']();

    expect(create).not.toHaveBeenCalled();
    expect(fixture.componentInstance['error']()).toContain('number and name');
  });

  it('Create_WithNoDates_Refuses', async () => {
    const create = vi.fn(() => of(undefined));

    const fixture = await render(ContractFormDialog, { api: api({ create }) });

    const component = fixture.componentInstance;

    component['contractNumber'].set('CON-2026-09');
    component['contractName'].set('Printer AMC');
    component['submit']();

    // A contract with no period cannot be reported on, chased for renewal, or
    // shown as expiring — the three things the register exists to do.
    expect(create).not.toHaveBeenCalled();
    expect(component['error']()).toContain('Start and end dates');
  });

  it('Create_WithAnEndDateBeforeTheStart_Refuses', async () => {
    const create = vi.fn(() => of(undefined));

    const fixture = await render(ContractFormDialog, { api: api({ create }) });

    const component = fixture.componentInstance;

    component['contractNumber'].set('CON-2026-09');
    component['contractName'].set('Printer AMC');
    component['setStartDate']('2026-12-31');
    component['setEndDate']('2026-01-01');
    component['submit']();

    expect(create).not.toHaveBeenCalled();
    expect(component['error']()).toContain('after the start date');
  });

  it('Create_WithTheSameDayForBoth_Refuses', async () => {
    const create = vi.fn(() => of(undefined));

    const fixture = await render(ContractFormDialog, { api: api({ create }) });

    const component = fixture.componentInstance;

    component['contractNumber'].set('CON-2026-09');
    component['contractName'].set('Printer AMC');
    component['setStartDate']('2026-06-01');
    component['setEndDate']('2026-06-01');
    component['submit']();

    // A zero-length contract is a typo every time, and it would sit in the
    // expiry report as permanently overdue.
    expect(create).not.toHaveBeenCalled();
  });

  it('Create_SendsDatesAsPlainDaysNotTimestamps', async () => {
    const create = vi.fn(() => of(undefined));

    const fixture = await render(ContractFormDialog, { api: api({ create }) });

    const component = fixture.componentInstance;

    component['contractNumber'].set('CON-2026-09');
    component['contractName'].set('Printer AMC');
    component['setStartDate']('2026-01-01');
    component['setEndDate']('2026-12-31');
    component['submit']();

    const [body] = create.mock.calls[0] as unknown as [
      { startDate: string; endDate: string; vendorId: number | null },
    ];

    // The column is a date, not a datetime. Sending an ISO timestamp would put
    // the contract a day out for anybody east of UTC, which is everybody here.
    expect(body.startDate).toBe('2026-01-01');
    expect(body.endDate).toBe('2026-12-31');
  });

  it('Create_WithoutAVendor_StillWorks', async () => {
    const create = vi.fn(() => of(undefined));

    const fixture = await render(ContractFormDialog, { api: api({ create }) });

    const component = fixture.componentInstance;

    component['contractNumber'].set('CON-2026-09');
    component['contractName'].set('Printer AMC');
    component['setStartDate']('2026-01-01');
    component['setEndDate']('2026-12-31');
    component['submit']();

    const [body] = create.mock.calls[0] as unknown as [{ vendorId: number | null }];

    // Plenty of cover is bought through a reseller nobody has set up as a
    // vendor yet, and blocking the record on that loses the renewal date.
    expect(body.vendorId).toBeNull();
  });

  it('SetStartDate_WithNothing_ClearsIt', async () => {
    const fixture = await render(ContractFormDialog, { api: api() });

    const component = fixture.componentInstance;

    component['setStartDate']('2026-01-01');

    expect(component['startDate']()).not.toBeNull();

    component['setStartDate'](null);

    // Clearing a date has to actually clear it: leaving the old one would save
    // a period the user believes they removed.
    expect(component['startDate']()).toBeNull();
  });

  it('SetEndDate_WithNothing_ClearsIt', async () => {
    const fixture = await render(ContractFormDialog, { api: api() });

    const component = fixture.componentInstance;

    component['setEndDate']('2026-12-31');
    component['setEndDate'](null);

    expect(component['endDate']()).toBeNull();
  });

  it('Create_WhenTheServerRefuses_StopsShowingItAsBusy', async () => {
    const fixture = await render(ContractFormDialog, {
      api: api({ create: () => apiError(409, 'CON-2026-09 already exists.') }),
    });

    const component = fixture.componentInstance;

    component['visible'].set(true);
    component['contractNumber'].set('CON-2026-09');
    component['contractName'].set('Printer AMC');
    component['setStartDate']('2026-01-01');
    component['setEndDate']('2026-12-31');
    component['submit']();

    fixture.detectChanges();
    await fixture.whenStable();

    // A dialog stuck on "Saving…" is one the user force-refreshes out of,
    // losing everything they typed. It also stays open, because a refused
    // create has not saved anything and closing would discard the form.
    expect(component['busy']()).toBe(false);
    expect(component['visible']()).toBe(true);
  });
});
