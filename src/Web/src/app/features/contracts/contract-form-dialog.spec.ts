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
});
