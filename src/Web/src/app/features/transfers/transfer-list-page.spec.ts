import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { Capabilities } from '../../core/auth/capabilities';
import { apiError } from '../../testing/api-stubs';
import { gridData, render, rowActions } from '../../testing/render';

import { TransferListPage } from './transfer-list-page';

const REQUESTED = {
  id: 1,
  assetId: 3,
  assetNumber: 'LAP-0003',
  assetName: 'Latitude',
  transferType: 'Branch',
  status: 'Requested',
  fromName: 'Head Office',
  toName: 'Bengaluru',
  requestedOnUtc: '2026-07-28T09:00:00Z',
  requestedByName: 'Anita R',
};

const APPROVED = { ...REQUESTED, id: 2, assetNumber: 'LAP-0004', status: 'Approved' };

const COMPLETED = { ...REQUESTED, id: 3, assetNumber: 'LAP-0005', status: 'Completed' };

const APPROVER = [Capabilities.transferView, Capabilities.transferApprove];

function api(rows: unknown[], extra: Record<string, unknown> = {}) {
  return { transfers: { list: rows, ...extra } };
}

describe('TransferListPage', () => {
  it('WithTransfers_PutsThemInTheGrid', async () => {
    const fixture = await render(TransferListPage, {
      api: api([REQUESTED, APPROVED]),
      capabilities: APPROVER,
    });

    const rows = gridData<{ assetNumber: string }>(fixture);

    expect(rows.map((row) => row.assetNumber)).toEqual(['LAP-0003', 'LAP-0004']);
  });

  it('Approve_CallsApproveForThatTransfer', async () => {
    const approve = vi.fn(() => of(undefined));

    const fixture = await render(TransferListPage, {
      api: api([REQUESTED], { approve }),
      capabilities: APPROVER,
    });

    fixture.componentInstance['approve'](REQUESTED as never);

    expect(approve).toHaveBeenCalledWith(1);
  });

  it('Reject_SendsAReason', async () => {
    const reject = vi.fn(() => of(undefined));

    const fixture = await render(TransferListPage, {
      api: api([REQUESTED], { reject }),
      capabilities: APPROVER,
    });

    fixture.componentInstance['reject'](REQUESTED as never);

    const [transferId, reason] = reject.mock.calls[0] as unknown as [number, string];

    expect(transferId).toBe(1);

    // The server requires one, and a rejected transfer with no stated cause is
    // a decision nobody can answer questions about later.
    expect(reason.length).toBeGreaterThan(0);
  });

  it('Complete_OnAStaleRow_SurfacesTheRefusal', async () => {
    // The row on screen can be a version behind by the time the click lands —
    // somebody else rejected it a second ago — so the server checks again.
    const fixture = await render(TransferListPage, {
      api: api([APPROVED], {
        complete: () => apiError(409, 'That transfer is no longer approved.'),
      }),
      capabilities: APPROVER,
    });

    fixture.componentInstance['complete'](APPROVED as never);

    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    // A stale grid must not read as a working button: the row stays put.
    expect(gridData(fixture)).toHaveLength(1);
  });

  it('Complete_CallsCompleteForThatTransfer', async () => {
    const complete = vi.fn(() => of(undefined));

    const fixture = await render(TransferListPage, {
      api: api([APPROVED], { complete }),
      capabilities: APPROVER,
    });

    fixture.componentInstance['complete'](APPROVED as never);

    expect(complete).toHaveBeenCalledWith(2);
  });

  it('WithoutApprovalCapability_CannotDecide', async () => {
    const fixture = await render(TransferListPage, {
      api: api([REQUESTED]),
      capabilities: [Capabilities.transferView],
    });

    expect(fixture.componentInstance['canApprove']()).toBe(false);
  });

  it('CountLabel_ReflectsHowManyAreListed', async () => {
    const fixture = await render(TransferListPage, {
      api: api([REQUESTED, APPROVED, COMPLETED]),
      capabilities: APPROVER,
    });

    expect(fixture.componentInstance['countLabel']()).toContain('3');
  });

  it('ARequestedTransfer_OffersApproveAndReject', async () => {
    const fixture = await render(TransferListPage, {
      api: api([REQUESTED]),
      capabilities: APPROVER,
    });

    // What a row offers is the decision this screen actually makes, and it is
    // made entirely inside the action template.
    expect(rowActions(fixture, REQUESTED).text).toContain('Approve');
    expect(rowActions(fixture, REQUESTED).text).toContain('Reject');
  });

  it('AnApprovedTransfer_OffersCompleteAndNotApproveAgain', async () => {
    const fixture = await render(TransferListPage, {
      api: api([APPROVED]),
      capabilities: APPROVER,
    });

    const actions = rowActions(fixture, APPROVED);

    // Approving twice is a second decision recorded against one request, and
    // the audit trail then disagrees with itself about who approved it.
    expect(actions.text).toContain('Complete');
    expect(actions.text).not.toContain('Approve');
  });

  it('ACompletedTransfer_OffersNothing', async () => {
    const fixture = await render(TransferListPage, {
      api: api([COMPLETED]),
      capabilities: APPROVER,
    });

    // The asset has already moved. Every button here would either do nothing or
    // undo something nobody asked to undo.
    expect(rowActions(fixture, COMPLETED).buttons).toHaveLength(0);
  });

  it('AnUnknownStatus_OffersNothing', async () => {
    const fixture = await render(TransferListPage, {
      api: api([{ ...REQUESTED, status: 'AwaitingFinance' }]),
      capabilities: APPROVER,
    });

    // The server owns this list and may grow it. Guessing an action for a
    // status this screen has never heard of is a button to nowhere.
    expect(rowActions(fixture, { ...REQUESTED, status: 'AwaitingFinance' }).buttons).toHaveLength(0);
  });
});
