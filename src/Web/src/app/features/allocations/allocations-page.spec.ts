import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { Capabilities } from '../../core/auth/capabilities';
import { apiError } from '../../testing/api-stubs';
import { gridData, render, rowActions, text } from '../../testing/render';

import { AllocationsPage } from './allocations-page';

const PENDING = [
  {
    id: 11,
    assetId: 3,
    assetNumber: 'LAP-0003',
    assetName: 'Latitude 5440',
    employeeId: 9,
    employeeName: 'Suresh Kumar',
    locationName: 'Bengaluru',
    requestedOnUtc: '2026-07-29T09:00:00Z',
    status: 'Pending',
  },
];

const ALLOCATIONS = [
  {
    id: 21,
    assetId: 3,
    assetNumber: 'LAP-0003',
    assetName: 'Latitude 5440',
    employeeName: 'Suresh Kumar',
    locationName: 'Bengaluru',
    allocatedOnUtc: '2026-06-01T09:00:00Z',
    expectedReturnDate: null,
    returnRequestedOnUtc: '2026-07-30T09:00:00Z',
    returnedOnUtc: null,
    status: 'ReturnRequested',
  },
  {
    id: 22,
    assetId: 4,
    assetNumber: 'LAP-0004',
    assetName: 'ThinkPad',
    employeeName: 'Anita R',
    locationName: 'Head Office',
    allocatedOnUtc: '2026-05-01T09:00:00Z',
    expectedReturnDate: null,
    returnRequestedOnUtc: null,
    returnedOnUtc: null,
    status: 'Active',
  },
];

const APPROVER = [Capabilities.allocationView, Capabilities.allocationApprove];

function api(extra: Record<string, unknown> = {}) {
  return { allocations: { list: ALLOCATIONS, pending: PENDING, ...extra } };
}

describe('AllocationsPage', () => {
  it('WithAllocations_PutsThemInTheGrid', async () => {
    const fixture = await render(AllocationsPage, { api: api(), capabilities: APPROVER });

    const rows = gridData<{ assetNumber: string }>(fixture);

    expect(rows.map((row) => row.assetNumber)).toEqual(['LAP-0003', 'LAP-0004']);
  });

  it('WithPendingApprovals_ShowsThemAboveTheRegister', async () => {
    const fixture = await render(AllocationsPage, { api: api(), capabilities: APPROVER });

    // The decision waiting on somebody comes first; the register is reference.
    expect(text(fixture)).toContain('Suresh Kumar');
    expect(fixture.componentInstance['pending']()).toHaveLength(1);
  });

  it('Approve_CallsApproveForThatRequest', async () => {
    const approve = vi.fn(() => of(undefined));

    const fixture = await render(AllocationsPage, {
      api: api({ approve }),
      capabilities: APPROVER,
    });

    fixture.componentInstance['approve'](PENDING[0]);

    expect(approve).toHaveBeenCalledWith(11);
  });

  it('Approve_WhenTheAssetWasTakenFirst_SurfacesTheConflict', async () => {
    // The real failure: two administrators allocate the same spare laptop at
    // the same instant, both pass a read-then-write check, and the database
    // refuses the second with 2601 translated to a 409.
    const fixture = await render(AllocationsPage, {
      api: api({
        approve: () => apiError(409, 'That asset is already allocated to somebody else.'),
      }),
      capabilities: APPROVER,
    });

    fixture.componentInstance['approve'](PENDING[0]);

    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    // The card stays: a refused approval that cleared it would read as done.
    expect(fixture.componentInstance['pending']()).toHaveLength(1);
  });

  it('Reject_CallsRejectForThatRequest', async () => {
    const reject = vi.fn(() => of(undefined));

    const fixture = await render(AllocationsPage, {
      api: api({ reject }),
      capabilities: APPROVER,
    });

    fixture.componentInstance['reject'](PENDING[0]);

    expect(reject).toHaveBeenCalledOnce();
    expect((reject.mock.calls[0] as unknown[])[0]).toBe(11);
  });

  it('ReceiveReturn_CallsItForThatAllocation', async () => {
    const receiveReturn = vi.fn(() => of(undefined));

    const fixture = await render(AllocationsPage, {
      api: api({ receiveReturn }),
      capabilities: APPROVER,
    });

    fixture.componentInstance['receiveReturn'](
      fixture.componentInstance['rows']()[0] as never,
    );

    expect(receiveReturn).toHaveBeenCalledWith(21);
  });

  it('WithoutApprovalCapability_CannotReceiveReturns', async () => {
    const fixture = await render(AllocationsPage, {
      api: api(),
      capabilities: [Capabilities.allocationView],
    });

    // Offering it to somebody the server will refuse reads as the system
    // being broken rather than as a permission they never had.
    expect(fixture.componentInstance['canReceive']()).toBe(false);
  });

  it('CountLabel_CountsTheRegisterNotThePendingCards', async () => {
    const fixture = await render(AllocationsPage, { api: api(), capabilities: APPROVER });

    expect(fixture.componentInstance['countLabel']()).toBe('2');
  });

  it('WithNothingAllocated_ShowsAZeroCount', async () => {
    const fixture = await render(AllocationsPage, {
      api: { allocations: { list: [], pending: [] } },
      capabilities: APPROVER,
    });

    expect(fixture.componentInstance['countLabel']()).toBe('0');
  });

  it('AnAllocationSomebodyAskedToHandBack_OffersReceiveReturn', async () => {
    const fixture = await render(AllocationsPage, { api: api(), capabilities: APPROVER });

    expect(rowActions(fixture, ALLOCATIONS[0]).text).toContain('Receive return');
  });

  it('AnActiveAllocation_OffersNothingToReceive', async () => {
    const fixture = await render(AllocationsPage, { api: api(), capabilities: APPROVER });

    // Nobody has asked for it back. Receiving it would take a laptop off
    // somebody who is still using it, in the register if not in fact.
    expect(rowActions(fixture, ALLOCATIONS[1]).buttons).toHaveLength(0);
  });

  it('WithoutTheApprovalCapability_OffersNothingEvenOnAReturnRequest', async () => {
    const fixture = await render(AllocationsPage, {
      api: api(),
      capabilities: [Capabilities.allocationView],
    });

    // The same capability the server checks. A button that comes back 403 is a
    // worse answer than no button.
    expect(rowActions(fixture, ALLOCATIONS[0]).buttons).toHaveLength(0);
  });
});
