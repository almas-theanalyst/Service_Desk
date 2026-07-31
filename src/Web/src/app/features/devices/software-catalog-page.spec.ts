import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { Capabilities } from '../../core/auth/capabilities';
import { apiError } from '../../testing/api-stubs';
import { gridData, render } from '../../testing/render';

import { SoftwareCatalogPage } from './software-catalog-page';

const LICENSED = {
  id: 1,
  softwareName: 'Fixture Designer',
  publisher: 'Fixture Co',
  licensedSeats: 10,
  contractId: 4,
  isBlacklisted: false,
  isActive: true,
  installedCount: 7,
};

const OVER_INSTALLED = { ...LICENSED, id: 2, softwareName: 'Fixture CAD', licensedSeats: 1, installedCount: 4 };

const UNLICENSED = { ...LICENSED, id: 3, softwareName: 'Fixture Tool', licensedSeats: null, installedCount: 2 };

const BLACKLISTED = { ...LICENSED, id: 4, softwareName: 'Fixture Torrent', isBlacklisted: true };

const RETIRED = { ...LICENSED, id: 5, softwareName: 'Fixture Old', isActive: false };

const MANAGER = [Capabilities.deviceView, Capabilities.deviceManage];

function api(rows: unknown[], extra: Record<string, unknown> = {}) {
  return { softwareCatalog: { list: rows, ...extra }, devices: {} };
}

describe('SoftwareCatalogPage', () => {
  it('WithTitles_PutsThemInTheGrid', async () => {
    const fixture = await render(SoftwareCatalogPage, {
      api: api([LICENSED, OVER_INSTALLED]),
      capabilities: MANAGER,
    });

    const rows = gridData<{ softwareName: string }>(fixture);

    expect(rows.map((row) => row.softwareName)).toEqual(['Fixture Designer', 'Fixture CAD']);
  });

  it('Remaining_ForALicensedTitle_IsSeatsMinusInstalls', async () => {
    const fixture = await render(SoftwareCatalogPage, {
      api: api([LICENSED]),
      capabilities: MANAGER,
    });

    expect(gridData<{ remainingLabel: string }>(fixture)[0].remainingLabel).toBe('3');
  });

  it('Remaining_WhenOverInstalled_ShowsTheNegativeRatherThanZero', async () => {
    const fixture = await render(SoftwareCatalogPage, {
      api: api([OVER_INSTALLED]),
      capabilities: MANAGER,
    });

    // The negative is the finding — it is how many licences somebody has to
    // buy. Clamping it at zero turns a purchase order into an audit surprise.
    expect(gridData<{ remainingLabel: string }>(fixture)[0].remainingLabel).toBe('-3');
  });

  it('Remaining_ForAnUnlicensedTitle_SaysSoRatherThanShowingANumber', async () => {
    const fixture = await render(SoftwareCatalogPage, {
      api: api([UNLICENSED]),
      capabilities: MANAGER,
    });

    // No licence count is a gap in the register; none left is a purchase to
    // make. They are different problems and should not read the same.
    expect(gridData<{ remainingLabel: string }>(fixture)[0].remainingLabel).toBe('Not licensed');
  });

  it('State_DistinguishesBlacklistedFromRetired', async () => {
    const fixture = await render(SoftwareCatalogPage, {
      api: api([LICENSED, BLACKLISTED, RETIRED]),
      capabilities: MANAGER,
    });

    const rows = gridData<{ stateLabel: string }>(fixture);

    expect(rows.map((row) => row.stateLabel)).toEqual(['Active', 'Blacklisted', 'Retired']);
  });

  it('IncludeInactive_AsksTheServerForRetiredRows', async () => {
    const list = vi.fn(() => of([LICENSED]));

    const fixture = await render(SoftwareCatalogPage, {
      api: { softwareCatalog: { list }, devices: {} },
      capabilities: MANAGER,
    });

    expect(list).toHaveBeenLastCalledWith(false);

    fixture.componentInstance['includeInactive'].set(true);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(list).toHaveBeenLastCalledWith(true);
  });

  it('OpenEdit_PrefillsFromTheRow', async () => {
    const fixture = await render(SoftwareCatalogPage, {
      api: api([LICENSED]),
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['openEdit'](LICENSED);

    expect(component['name']()).toBe('Fixture Designer');
    expect(component['seats']()).toBe(10);
    expect(component['formOpen']()).toBe(true);
  });

  it('OpenAdd_ClearsWhatTheLastEditLeft', async () => {
    const fixture = await render(SoftwareCatalogPage, {
      api: api([LICENSED]),
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['openEdit'](LICENSED);
    component['openAdd']();

    expect(component['name']()).toBe('');
    expect(component['editing']()).toBeNull();
  });

  it('Save_OnANewTitle_Creates', async () => {
    const create = vi.fn(() => of(LICENSED));
    const update = vi.fn(() => of(undefined));

    const fixture = await render(SoftwareCatalogPage, {
      api: api([], { create, update }),
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['openAdd']();
    component['name'].set('Fixture New');
    component['save']();

    expect(create).toHaveBeenCalledOnce();
    expect(update).not.toHaveBeenCalled();
  });

  it('Save_OnAnExistingTitle_UpdatesAndKeepsTheContractLink', async () => {
    const update = vi.fn(() => of(undefined));

    const fixture = await render(SoftwareCatalogPage, {
      api: api([LICENSED], { update }),
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['openEdit'](LICENSED);
    component['seats'].set(20);
    component['save']();

    const [entryId, request] = update.mock.calls[0] as unknown as [
      number,
      { licensedSeats: number | null; contractId: number | null },
    ];

    expect(entryId).toBe(1);
    expect(request.licensedSeats).toBe(20);

    // Nothing on this form edits the contract link, so sending null would
    // silently detach the licence from the contract that paid for it.
    expect(request.contractId).toBe(4);
  });

  it('Save_WithABlankPublisher_SendsNullRatherThanAnEmptyString', async () => {
    const create = vi.fn(() => of(LICENSED));

    const fixture = await render(SoftwareCatalogPage, {
      api: api([], { create }),
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['openAdd']();
    component['name'].set('Fixture New');
    component['save']();

    const [request] = create.mock.calls[0] as unknown as [{ publisher: string | null }];

    expect(request.publisher).toBeNull();
  });

  it('Save_WithNoName_DoesNotCallTheServer', async () => {
    const create = vi.fn(() => of(LICENSED));

    const fixture = await render(SoftwareCatalogPage, {
      api: api([], { create }),
      capabilities: MANAGER,
    });

    fixture.componentInstance['save']();

    expect(create).not.toHaveBeenCalled();
  });

  it('Retire_SaysWhyItIsNotADelete', async () => {
    const fixture = await render(SoftwareCatalogPage, {
      api: api([LICENSED]),
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['openRetire'](LICENSED);

    // The reason matters: a licence held last year is part of the answer to
    // "were we compliant then".
    expect(component['retireMessage']()).toContain('were we compliant');
  });

  it('Retire_CallsDeactivateForThatEntry', async () => {
    const deactivate = vi.fn(() => of(undefined));

    const fixture = await render(SoftwareCatalogPage, {
      api: api([LICENSED], { deactivate }),
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['openRetire'](LICENSED);
    component['retire']();

    expect(deactivate).toHaveBeenCalledWith(1);
  });

  it('IssueKey_ShowsThePlaintextExactlyOnce', async () => {
    const issueKey = vi.fn(() => of({ id: 8, keyName: 'batch-a', plaintextKey: 'ams_live_abc123' }));

    const fixture = await render(SoftwareCatalogPage, {
      api: { softwareCatalog: { list: [] }, devices: { issueKey } },
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['openIssueKey']();
    component['keyName'].set('batch-a');
    component['issueKey']();

    fixture.detectChanges();
    await fixture.whenStable();

    // Held on screen rather than toasted: a toast disappears, and this is the
    // only moment the value is ever readable.
    expect(component['issuedKey']()?.plaintextKey).toBe('ams_live_abc123');
  });

  it('IssueKey_ReopeningTheDialog_DoesNotShowTheLastKey', async () => {
    const fixture = await render(SoftwareCatalogPage, {
      api: {
        softwareCatalog: { list: [] },
        devices: { issueKey: () => of({ id: 8, keyName: 'a', plaintextKey: 'secret' }) },
      },
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['openIssueKey']();
    component['keyName'].set('batch-a');
    component['issueKey']();

    component['openIssueKey']();

    // A credential left on screen for the next person to reopen is a leak.
    expect(component['issuedKey']()).toBeNull();
  });

  it('IssueKey_WithNoName_DoesNotCallTheServer', async () => {
    const issueKey = vi.fn(() => of({ id: 1, keyName: '', plaintextKey: '' }));

    const fixture = await render(SoftwareCatalogPage, {
      api: { softwareCatalog: { list: [] }, devices: { issueKey } },
      capabilities: MANAGER,
    });

    fixture.componentInstance['issueKey']();

    expect(issueKey).not.toHaveBeenCalled();
  });

  it('Save_WhenTheServerRefuses_LeavesTheDialogOpen', async () => {
    const fixture = await render(SoftwareCatalogPage, {
      api: api([], { create: () => apiError(409, 'Already catalogued.') }),
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['openAdd']();
    component['name'].set('Fixture Designer');
    component['save']();

    fixture.detectChanges();
    await fixture.whenStable();

    expect(component['formOpen']()).toBe(true);
    expect(component['busy']()).toBe(false);
  });

  it('WithoutDeviceManage_OffersNoWriteControls', async () => {
    const fixture = await render(SoftwareCatalogPage, {
      api: api([LICENSED]),
      capabilities: [Capabilities.deviceView],
    });

    expect(fixture.componentInstance['canManage']()).toBe(false);
  });
});
