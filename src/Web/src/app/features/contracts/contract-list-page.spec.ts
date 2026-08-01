import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { Capabilities } from '../../core/auth/capabilities';
import { apiError } from '../../testing/api-stubs';
import { gridData, render, rowActions, text } from '../../testing/render';

import { ContractListPage } from './contract-list-page';

const CONTRACTS = [
  {
    id: 1,
    contractNumber: 'CON-2026-04',
    contractName: 'Laptop AMC 2026',
    contractType: 'AMC',
    vendorName: 'Dell India',
    startDate: '2026-01-01',
    endDate: '2026-12-31',
    daysToExpiry: 153,
    contractValue: 480000,
    coveredAssetCount: 42,
    autoRenew: false,
    renewalCount: 1,
  },
  {
    id: 2,
    contractNumber: 'CON-2025-11',
    contractName: 'Antivirus licences',
    contractType: 'License',
    vendorName: null,
    startDate: '2025-01-01',
    endDate: '2026-08-05',
    daysToExpiry: 5,
    contractValue: 90000,
    coveredAssetCount: 210,
    autoRenew: true,
    renewalCount: 0,
  },
];

const ALL = [Capabilities.contractManage, Capabilities.reportView];

function api(extra: Record<string, unknown> = {}) {
  return { contracts: { list: CONTRACTS, ...extra } };
}

describe('ContractListPage', () => {
  it('WithContracts_PutsThemInTheGrid', async () => {
    const fixture = await render(ContractListPage, { api: api(), capabilities: ALL });

    const rows = gridData<{ contractNumber: string }>(fixture);

    expect(rows.map((row) => row.contractNumber)).toEqual(['CON-2026-04', 'CON-2025-11']);
  });

  it('ExpiryLabel_ForAFutureDate_CountsDaysRemaining', async () => {
    const fixture = await render(ContractListPage, { api: api(), capabilities: ALL });

    expect(fixture.componentInstance['expiryLabel'](153)).toBe('153 days');
  });

  it('ExpiryLabel_ForAPastDate_SaysOverdueRatherThanANegativeNumber', async () => {
    const fixture = await render(ContractListPage, { api: api(), capabilities: ALL });

    // "-12 days" reads as a bug; "12d overdue" reads as the fact it is.
    expect(fixture.componentInstance['expiryLabel'](-12)).toBe('12d overdue');
  });

  it('ToneClass_EscalatesAsExpiryApproaches', async () => {
    const fixture = await render(ContractListPage, { api: api(), capabilities: ALL });

    const tone = fixture.componentInstance['toneClass'];

    expect(tone(5)).toContain('danger');
    expect(tone(30)).toContain('warn');
    expect(tone(200)).toContain('ok');
  });

  it('OpenEdit_TargetsThatContractById', async () => {
    const fixture = await render(ContractListPage, { api: api(), capabilities: ALL });

    const component = fixture.componentInstance;

    component['openEdit'](CONTRACTS[0]);

    // By id, so the dialog reads current values rather than editing a row that
    // has been sitting on screen.
    expect(component['editTarget']()).toBe(1);
    expect(component['formOpen']()).toBe(true);
  });

  it('OpenDelete_SaysWhatIsLost', async () => {
    const fixture = await render(ContractListPage, { api: api(), capabilities: ALL });

    const component = fixture.componentInstance;

    component['openDelete'](CONTRACTS[0]);

    const message = component['deleteMessage']();

    expect(message).toContain('Laptop AMC 2026');

    // Deleting takes the coverage with it, which is the part somebody would not
    // predict from the word "delete".
    expect(message).toContain('expiry report');
  });

  it('ConfirmDelete_CallsDeleteForTheChosenContract', async () => {
    const remove = vi.fn(() => of(undefined));

    const fixture = await render(ContractListPage, {
      api: api({ delete: remove }),
      capabilities: ALL,
    });

    const component = fixture.componentInstance;

    component['openDelete'](CONTRACTS[1]);
    component['confirmDelete']();

    expect(remove).toHaveBeenCalledWith(2);
  });

  it('ConfirmDelete_WithNothingChosen_DoesNothing', async () => {
    const remove = vi.fn(() => of(undefined));

    const fixture = await render(ContractListPage, {
      api: api({ delete: remove }),
      capabilities: ALL,
    });

    fixture.componentInstance['confirmDelete']();

    expect(remove).not.toHaveBeenCalled();
  });

  it('ConfirmDelete_WhenTheServerRefuses_SurfacesIt', async () => {
    const fixture = await render(ContractListPage, {
      api: api({ delete: () => apiError(409, 'Assets are still covered.') }),
      capabilities: ALL,
    });

    const component = fixture.componentInstance;

    component['openDelete'](CONTRACTS[0]);
    component['confirmDelete']();

    fixture.detectChanges();
    await fixture.whenStable();

    // The row stays: a refused delete that cleared the selection would look
    // like it had worked.
    expect(gridData(fixture)).toHaveLength(2);
  });

  it('WithoutContractManage_OffersNoWriteActions', async () => {
    const fixture = await render(ContractListPage, {
      api: api(),
      capabilities: [Capabilities.reportView],
    });

    expect(fixture.componentInstance['canManage']()).toBe(false);
  });

  it('RenewMessage_NamesTheNewEndDate', async () => {
    const fixture = await render(ContractListPage, { api: api(), capabilities: ALL });

    const component = fixture.componentInstance;

    component['openRenew'](CONTRACTS[0]);

    const message = component['renewMessage']();

    expect(message).toContain('Laptop AMC 2026');
    expect(message).toContain('2027');
  });

  it('ConfirmRenew_ExtendsTheEndDateByAYear', async () => {
    const renew = vi.fn(() => of(undefined));

    const fixture = await render(ContractListPage, {
      api: api({ renew }),
      capabilities: ALL,
    });

    const component = fixture.componentInstance;

    component['openRenew'](CONTRACTS[0]);
    component['confirmRenew']();

    // A year, not a guess: the server stores the date the client computed, so
    // an off-by-one here silently shortens or extends real cover.
    expect(renew).toHaveBeenCalledWith(1, '2027-12-31');
  });

  it('ConfirmRenew_AcrossALeapDay_LandsOnARealDate', async () => {
    const renew = vi.fn(() => of(undefined));

    const fixture = await render(ContractListPage, {
      api: api({
        list: [{ ...CONTRACTS[0], id: 9, endDate: '2028-02-29' }],
        renew,
      }),
      capabilities: ALL,
    });

    fixture.componentInstance['openRenew']({ ...CONTRACTS[0], id: 9, endDate: '2028-02-29' });
    fixture.componentInstance['confirmRenew']();

    // 29 February plus one year is not a date. Rolling into 1 March is the only
    // answer that exists; silently producing "2029-02-29" would be rejected by
    // the server after the dialog had already closed.
    expect(renew).toHaveBeenCalledWith(9, '2029-03-01');
  });

  it('ConfirmRenew_WithNothingChosen_DoesNothing', async () => {
    const renew = vi.fn(() => of(undefined));

    const fixture = await render(ContractListPage, {
      api: api({ renew }),
      capabilities: ALL,
    });

    fixture.componentInstance['confirmRenew']();

    expect(renew).not.toHaveBeenCalled();
  });

  it('ConfirmRenew_WhenTheServerRefuses_SurfacesIt', async () => {
    const fixture = await render(ContractListPage, {
      api: api({ renew: () => apiError(409, 'That contract was already renewed today.') }),
      capabilities: ALL,
    });

    const component = fixture.componentInstance;

    component['openRenew'](CONTRACTS[0]);

    expect(() => component['confirmRenew']()).not.toThrow();
  });

  it('WithNoContracts_ShowsNoCountBadge', async () => {
    const fixture = await render(ContractListPage, {
      api: { contracts: { list: [] } },
      capabilities: ALL,
    });

    // The page still reports its count; the header decides a zero is not worth
    // a badge, once, for all twelve list screens. This screen used to show "0"
    // beside an empty grid that already said the same thing.
    expect(fixture.componentInstance['countLabel']()).toBe('0');
    expect(text(fixture)).not.toContain('0');
  });

  it('WithContractManage_ARowOffersRenewEditAndDelete', async () => {
    const fixture = await render(ContractListPage, { api: api(), capabilities: ALL });

    const actions = rowActions(fixture, CONTRACTS[0]).text;

    expect(actions).toContain('Renew');
    expect(actions).toContain('Edit');
    expect(actions).toContain('Delete');
  });

  it('WithoutContractManage_ARowOffersNoneOfThem', async () => {
    const fixture = await render(ContractListPage, {
      api: api(),
      capabilities: [Capabilities.reportView],
    });

    // Read-only means read-only per row, not just on the toolbar: somebody who
    // can see the register must not be offered Delete on it.
    expect(rowActions(fixture, CONTRACTS[0]).buttons).toHaveLength(0);
  });
});
