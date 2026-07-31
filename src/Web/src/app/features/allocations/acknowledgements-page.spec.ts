import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { apiError } from '../../testing/api-stubs';
import { gridData, render, text } from '../../testing/render';

import { AcknowledgementsPage } from './acknowledgements-page';

const NOT_GENERATED = {
  id: 1,
  allocationId: 21,
  assetNumber: 'LAP-0001',
  assetName: 'Latitude',
  employeeName: 'Suresh Kumar',
  status: 'NotGenerated',
  signedOnUtc: null,
  managerApprovedOnUtc: null,
};

const PENDING_SIGNATURE = { ...NOT_GENERATED, id: 2, allocationId: 22, status: 'PendingSignature' };

const PENDING_APPROVAL = {
  ...NOT_GENERATED,
  id: 3,
  allocationId: 23,
  status: 'PendingManagerApproval',
  signedOnUtc: '2026-07-29T09:00:00Z',
};

const COMPLETED = {
  ...NOT_GENERATED,
  id: 4,
  allocationId: 24,
  status: 'Completed',
  signedOnUtc: '2026-07-20T09:00:00Z',
  managerApprovedOnUtc: '2026-07-21T09:00:00Z',
};

const SITES = [
  {
    id: 7,
    siteName: 'Fujitec Tower',
    city: 'Bengaluru',
    latitude: null,
    longitude: null,
    isActive: true,
    installedAssetCount: 3,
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

function api(rows: unknown[], extra: Record<string, unknown> = {}) {
  return {
    acknowledgements: { list: rows, sites: SITES, ...extra },
    assets: { list: ASSETS },
  };
}

describe('AcknowledgementsPage', () => {
  it('WithRows_PutsThemInTheGrid', async () => {
    const fixture = await render(AcknowledgementsPage, {
      api: api([NOT_GENERATED, PENDING_SIGNATURE]),
    });

    expect(gridData(fixture)).toHaveLength(2);
  });

  it('ActionLabel_NamesTheNextStepForEachStatus', async () => {
    const fixture = await render(AcknowledgementsPage, { api: api([NOT_GENERATED]) });

    const label = fixture.componentInstance['actionLabel'];

    expect(label('NotGenerated')).toContain('Generate');
    expect(label('PendingSignature')).toContain('signature');
    expect(label('PendingManagerApproval')).toContain('approve');
  });

  it('ActionLabel_ForACompletedRow_OffersNothing', async () => {
    const fixture = await render(AcknowledgementsPage, { api: api([COMPLETED]) });

    // A button on a finished row either does nothing or undoes something
    // nobody asked to undo.
    expect(fixture.componentInstance['actionLabel']('Completed')).toBeNull();
  });

  it('ActionLabel_ForAnUnknownStatus_OffersNothing', async () => {
    const fixture = await render(AcknowledgementsPage, { api: api([COMPLETED]) });

    // The server owns the status list and may grow it. Guessing a step for a
    // status this screen has never heard of would be a button to nowhere.
    expect(fixture.componentInstance['actionLabel']('SomethingNew')).toBeNull();
  });

  it('Advance_FromNotGenerated_GeneratesTheDocument', async () => {
    const generate = vi.fn(() => of(undefined));
    const sign = vi.fn(() => of(undefined));

    const fixture = await render(AcknowledgementsPage, {
      api: api([NOT_GENERATED], { generate, sign }),
    });

    fixture.componentInstance['advance'](NOT_GENERATED);

    // Three real endpoints, not one invented "advance" — deciding what comes
    // next is the server's rule, and a client that guessed would be a second
    // copy of the state machine.
    expect(generate).toHaveBeenCalledWith(21);
    expect(sign).not.toHaveBeenCalled();
  });

  it('Advance_FromPendingSignature_Signs', async () => {
    const sign = vi.fn(() => of(undefined));
    const approve = vi.fn(() => of(undefined));

    const fixture = await render(AcknowledgementsPage, {
      api: api([PENDING_SIGNATURE], { sign, approve }),
    });

    fixture.componentInstance['advance'](PENDING_SIGNATURE);

    expect(sign).toHaveBeenCalledOnce();
    expect((sign.mock.calls[0] as unknown[])[0]).toBe(22);
    expect(approve).not.toHaveBeenCalled();
  });

  it('Advance_FromPendingApproval_Approves', async () => {
    const approve = vi.fn(() => of(undefined));

    const fixture = await render(AcknowledgementsPage, {
      api: api([PENDING_APPROVAL], { approve }),
    });

    fixture.componentInstance['advance'](PENDING_APPROVAL);

    expect(approve).toHaveBeenCalledWith(23);
  });

  it('Advance_WhenTheServerRefuses_LeavesTheRowWhereItWas', async () => {
    const fixture = await render(AcknowledgementsPage, {
      api: api([PENDING_SIGNATURE], {
        sign: () => apiError(409, 'That acknowledgement is already signed.'),
      }),
    });

    fixture.componentInstance['advance'](PENDING_SIGNATURE);

    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(gridData(fixture)).toHaveLength(1);
  });

  it('Sites_ShowHowManyAssetsAreInstalledAtEach', async () => {
    const fixture = await render(AcknowledgementsPage, { api: api([]) });

    expect(fixture.componentInstance['sites']()).toHaveLength(1);
    expect(text(fixture)).toContain('Fujitec Tower');
  });

  it('MapAsset_SendsTheSiteAndTheAsset', async () => {
    const mapAsset = vi.fn(() => of(undefined));

    const fixture = await render(AcknowledgementsPage, { api: api([], { mapAsset }) });

    fixture.componentInstance['mapAsset'](SITES[0]);

    expect(mapAsset).toHaveBeenCalledWith(7, 3);
  });

  it('MapAsset_WithNothingInStock_DoesNothing', async () => {
    const mapAsset = vi.fn(() => of(undefined));

    const fixture = await render(AcknowledgementsPage, {
      api: {
        acknowledgements: { list: [], sites: SITES, mapAsset },
        assets: { list: { items: [], totalCount: 0 } },
      },
    });

    fixture.componentInstance['mapAsset'](SITES[0]);

    // Nothing to map is a normal state, not an error worth a round trip.
    expect(mapAsset).not.toHaveBeenCalled();
  });

  it('CountLabel_CountsTheAcknowledgements', async () => {
    const fixture = await render(AcknowledgementsPage, {
      api: api([NOT_GENERATED, PENDING_SIGNATURE, COMPLETED]),
    });

    expect(fixture.componentInstance['countLabel']()).toBe('3');
  });
});
