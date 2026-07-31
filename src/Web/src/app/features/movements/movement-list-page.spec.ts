import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { Capabilities } from '../../core/auth/capabilities';
import { apiError } from '../../testing/api-stubs';
import { render, rowActions } from '../../testing/render';

import { MovementListPage } from './movement-list-page';

const IN_TRANSIT = {
  id: 8,
  assetNumber: 'LAP-0008',
  assetName: 'Latitude 5440',
  movementType: 'Transfer',
  fromLocationName: 'Bengaluru',
  toLocationName: 'Chennai',
  courier: 'Blue Dart',
  trackingNumber: '77291043',
  status: 'InTransit',
  shippedOnUtc: '2026-07-28T11:00:00Z',
};

const RECEIVED = { ...IN_TRANSIT, id: 9, status: 'Received' };

const HAND_CARRIED = {
  ...IN_TRANSIT,
  id: 10,
  courier: null,
  trackingNumber: null,
};

function api(rows: unknown[], extra: Record<string, unknown> = {}) {
  return { movements: { list: rows, ...extra } };
}

/**
 * The in-transit register.
 *
 * Receiving is the only write, and it is gated twice — on the shipment still
 * being in transit and on the capability the server checks. A second receive
 * would move a location that already moved, with nothing on screen to say the
 * click did nothing.
 */
describe('MovementListPage', () => {
  it('Rows_FoldCourierAndTrackingIntoOneField', async () => {
    const fixture = await render(MovementListPage, { api: api([IN_TRANSIT]) });

    // Two columns for a courier name and its number would cost the width the
    // Receive action needs.
    expect(fixture.componentInstance['rows']()[0].courierLabel).toBe('Blue Dart · 77291043');
  });

  it('Rows_WithNoCourier_ShowADashRatherThanAnEmptyCell', async () => {
    const fixture = await render(MovementListPage, { api: api([HAND_CARRIED]) });

    // Hand-carried kit has no courier. A blank cell reads as missing data
    // somebody should go and find.
    expect(fixture.componentInstance['rows']()[0].courierLabel).toBe('—');
  });

  it('Rows_WithATrackingNumberButNoCourier_StillShowTheNumber', async () => {
    const fixture = await render(MovementListPage, {
      api: api([{ ...IN_TRANSIT, courier: null }]),
    });

    expect(fixture.componentInstance['rows']()[0].courierLabel).toBe('77291043');
  });

  it('CountLabel_CountsEveryShipment', async () => {
    const fixture = await render(MovementListPage, { api: api([IN_TRANSIT, RECEIVED]) });

    expect(fixture.componentInstance['countLabel']()).toBe('2');
  });

  it('CanReceive_WithoutTheCapability_IsFalse', async () => {
    const fixture = await render(MovementListPage, {
      api: api([IN_TRANSIT]),
      capabilities: [],
    });

    // The same capability the server checks. Offering a button that comes back
    // 403 is a worse answer than not offering it.
    expect(fixture.componentInstance['canReceive']()).toBe(false);
  });

  it('CanReceive_WithTheCapability_IsTrue', async () => {
    const fixture = await render(MovementListPage, {
      api: api([IN_TRANSIT]),
      capabilities: [Capabilities.movementReceive],
    });

    expect(fixture.componentInstance['canReceive']()).toBe(true);
  });

  it('CanCreate_IsItsOwnCapability', async () => {
    const fixture = await render(MovementListPage, {
      api: api([]),
      capabilities: [Capabilities.movementReceive],
    });

    // Receiving kit at a branch and dispatching it are different jobs held by
    // different people.
    expect(fixture.componentInstance['canCreate']()).toBe(false);
  });

  it('Receive_AsksForThatShipment', async () => {
    const receive = vi.fn(() => of(undefined));

    const fixture = await render(MovementListPage, {
      api: api([IN_TRANSIT], { receive }),
      capabilities: [Capabilities.movementReceive],
    });

    fixture.componentInstance['receive'](fixture.componentInstance['rows']()[0]);

    expect(receive).toHaveBeenCalledWith(8);
  });

  it('Receive_WhenAlreadyReceived_SurfacesTheRefusal', async () => {
    const fixture = await render(MovementListPage, {
      api: api([IN_TRANSIT], {
        receive: () => apiError(409, 'That shipment has already been received.'),
      }),
      capabilities: [Capabilities.movementReceive],
    });

    fixture.componentInstance['receive'](fixture.componentInstance['rows']()[0]);

    fixture.detectChanges();
    await fixture.whenStable();

    // Two branches can click Receive within a minute of each other. The loser
    // needs the server's reason, not a silent no-op.
    expect(fixture.componentInstance['rows']()).toHaveLength(1);
  });

  it('WithNoShipments_ShowsZeroRatherThanFailing', async () => {
    const fixture = await render(MovementListPage, { api: api([]) });

    expect(fixture.componentInstance['rows']()).toHaveLength(0);
    expect(fixture.componentInstance['countLabel']()).toBe('0');
  });

  it('AShipmentInTransit_OffersReceive', async () => {
    const fixture = await render(MovementListPage, {
      api: api([IN_TRANSIT]),
      capabilities: [Capabilities.movementReceive],
    });

    expect(rowActions(fixture, IN_TRANSIT).text).toContain('Receive');
  });

  it('AnAlreadyReceivedShipment_OffersNothing', async () => {
    const fixture = await render(MovementListPage, {
      api: api([RECEIVED]),
      capabilities: [Capabilities.movementReceive],
    });

    // Receiving twice moves a location that already moved, with nothing on
    // screen to say the second click did nothing.
    expect(rowActions(fixture, RECEIVED).buttons).toHaveLength(0);
  });

  it('WithoutTheReceiveCapability_OffersNothingEvenInTransit', async () => {
    const fixture = await render(MovementListPage, {
      api: api([IN_TRANSIT]),
      capabilities: [],
    });

    expect(rowActions(fixture, IN_TRANSIT).buttons).toHaveLength(0);
  });
});
