import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { Capabilities } from '../../core/auth/capabilities';
import { apiError } from '../../testing/api-stubs';
import { gridData, render, text } from '../../testing/render';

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

  it('WithNoContracts_ShowsAZeroCount', async () => {
    const fixture = await render(ContractListPage, {
      api: { contracts: { list: [] } },
      capabilities: ALL,
    });

    expect(text(fixture)).toContain('0');
  });
});
