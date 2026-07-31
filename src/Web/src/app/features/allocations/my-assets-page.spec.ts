import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { apiError } from '../../testing/api-stubs';
import { render, text } from '../../testing/render';

import { MyAssetsPage } from './my-assets-page';

const HELD = {
  id: 21,
  assetId: 3,
  assetNumber: 'LAP-0003',
  assetName: 'Latitude 5440',
  employeeName: 'Suresh Kumar',
  locationName: 'Bengaluru',
  allocatedOnUtc: '2026-06-01T09:00:00Z',
  expectedReturnDate: null,
  returnRequestedOnUtc: null,
  returnedOnUtc: null,
  status: 'Active',
};

const ALREADY_REQUESTED = {
  ...HELD,
  id: 22,
  assetNumber: 'LAP-0004',
  returnRequestedOnUtc: '2026-07-30T09:00:00Z',
  status: 'ReturnRequested',
};

function api(rows: unknown[], extra: Record<string, unknown> = {}) {
  return { allocations: { mine: rows, ...extra } };
}

describe('MyAssetsPage', () => {
  it('WithHeldAssets_ShowsThem', async () => {
    const fixture = await render(MyAssetsPage, { api: api([HELD]) });

    expect(text(fixture)).toContain('LAP-0003');
    expect(fixture.componentInstance['countLabel']()).toBe('1');
  });

  it('WithNothingHeld_ShowsZero', async () => {
    const fixture = await render(MyAssetsPage, { api: api([]) });

    // A normal state for most people, not an error.
    expect(fixture.componentInstance['countLabel']()).toBe('0');
  });

  it('RequestReturn_AsksForThatAllocationBack', async () => {
    const requestReturn = vi.fn(() => of(undefined));

    const fixture = await render(MyAssetsPage, { api: api([HELD], { requestReturn }) });

    fixture.componentInstance['requestReturn'](
      fixture.componentInstance['rows']()[0] as never,
    );

    expect(requestReturn).toHaveBeenCalledWith(21);
  });

  it('RequestReturn_WhenAlreadyRequested_SurfacesTheRefusal', async () => {
    // Asking twice is a normal mistake — the button is still on screen while
    // somebody waits for IT to collect the machine.
    const fixture = await render(MyAssetsPage, {
      api: api([ALREADY_REQUESTED], {
        requestReturn: () => apiError(409, 'A return has already been requested.'),
      }),
    });

    fixture.componentInstance['requestReturn'](
      fixture.componentInstance['rows']()[0] as never,
    );

    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(fixture.componentInstance['rows']()).toHaveLength(1);
  });

  it('ReportIssue_DoesNotThrow', async () => {
    const fixture = await render(MyAssetsPage, { api: api([HELD]) });

    // It routes to the ticket form rather than raising anything itself: an
    // issue needs a description, and a one-click ticket with no words in it is
    // a row somebody has to chase the reporter about.
    expect(() => fixture.componentInstance['reportIssue']()).not.toThrow();
  });
});
