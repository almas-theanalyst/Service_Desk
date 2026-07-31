import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { Capabilities } from '../../core/auth/capabilities';
import { apiError } from '../../testing/api-stubs';
import { render, text } from '../../testing/render';

import { PvCyclePage } from './pv-cycle-page';

const ACTIVE = { cycleId: 4, cycleName: 'FY2026 Q3 count', verifiedCount: 30, totalCount: 120 };

const CYCLES = [
  { id: 4, cycleName: 'FY2026 Q3 count', startDate: '2026-07-01', endDate: '2026-09-30', isActive: true, closedOnUtc: null, verifiedCount: 30 },
  { id: 3, cycleName: 'FY2026 Q2 count', startDate: '2026-04-01', endDate: '2026-06-30', isActive: false, closedOnUtc: '2026-07-01T00:00:00Z', verifiedCount: 118 },
];

const MANAGER = [
  Capabilities.verificationView,
  Capabilities.verificationRecord,
  Capabilities.verificationCycleManage,
];

function api(extra: Record<string, unknown> = {}) {
  return { verification: { currentCycle: ACTIVE, cycles: CYCLES, rows: [], ...extra } };
}

describe('PvCyclePage', () => {
  it('WithAnActiveCycle_ShowsItsProgress', async () => {
    const fixture = await render(PvCyclePage, { api: api(), capabilities: MANAGER });

    expect(fixture.componentInstance['progressPercent']()).toBe(25);
    expect(text(fixture)).toContain('FY2026 Q3 count');
  });

  it('WithNoActiveCycle_SaysSoRatherThanLoadingForever', async () => {
    const fixture = await render(PvCyclePage, {
      api: api({ currentCycle: null }),
      capabilities: MANAGER,
    });

    // Between rounds is a normal state, not a pending one. "Loading" forever
    // is how a working screen looks broken.
    expect(text(fixture)).toContain('No cycle is open');
  });

  it('WithNoActiveCycle_OffersToOpenOne', async () => {
    const fixture = await render(PvCyclePage, {
      api: api({ currentCycle: null }),
      capabilities: MANAGER,
    });

    expect(text(fixture)).toContain('Open a cycle');
  });

  it('WithAnActiveCycle_OffersToCloseItRatherThanOpenAnother', async () => {
    const fixture = await render(PvCyclePage, { api: api(), capabilities: MANAGER });

    const rendered = text(fixture);

    // Two open cycles would split every verification between them.
    expect(rendered).toContain('Close cycle');
    expect(rendered).not.toContain('Open a cycle');
  });

  it('WithoutCycleManage_ShowsNeitherControl', async () => {
    const fixture = await render(PvCyclePage, {
      api: api(),
      capabilities: [Capabilities.verificationView, Capabilities.verificationRecord],
    });

    // Recording conditions all day and deciding a count is finished are
    // different decisions by different people.
    expect(fixture.componentInstance['canManageCycles']()).toBe(false);
    expect(text(fixture)).not.toContain('Close cycle');
  });

  it('PastCycles_LabelWhichIsStillOpen', async () => {
    const fixture = await render(PvCyclePage, { api: api(), capabilities: MANAGER });

    const rows = fixture.componentInstance['pastCycles']();

    expect(rows.map((row) => row.stateLabel)).toEqual(['Active', 'Closed']);
  });

  it('OpenNewCycle_StartsTodayAndClearsTheLastName', async () => {
    const fixture = await render(PvCyclePage, {
      api: api({ currentCycle: null }),
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['newName'].set('leftover');
    component['openNewCycle']();

    expect(component['newName']()).toBe('');
    expect(component['newStart']()).not.toBeNull();
    expect(component['newOpen']()).toBe(true);
  });

  it('CreateCycle_WithNoEndDate_StaysDisabled', async () => {
    const fixture = await render(PvCyclePage, {
      api: api({ currentCycle: null }),
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['openNewCycle']();
    component['newName'].set('FY2026 Q4 count');

    expect(component['canOpenCycle']()).toBe(false);

    component['setEnd'](new Date('2026-12-31'));

    expect(component['canOpenCycle']()).toBe(true);
  });

  it('CreateCycle_SendsDatesAsPlainDaysNotTimestamps', async () => {
    const createCycle = vi.fn(() => of(CYCLES[0]));

    const fixture = await render(PvCyclePage, {
      api: api({ currentCycle: null, createCycle }),
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['openNewCycle']();
    component['newName'].set('FY2026 Q4 count');
    component['setStart'](new Date('2026-10-01T00:00:00Z'));
    component['setEnd'](new Date('2026-12-31T00:00:00Z'));
    component['createCycle']();

    const [request] = createCycle.mock.calls[0] as unknown as [
      { cycleName: string; startDate: string; endDate: string },
    ];

    expect(request.cycleName).toBe('FY2026 Q4 count');

    // The column is a date, not a datetime — sending an instant would make the
    // stored day depend on the browser's timezone.
    expect(request.startDate).toBe('2026-10-01');
    expect(request.endDate).toBe('2026-12-31');
  });

  it('CreateCycle_OnSuccess_ClosesTheDialog', async () => {
    const fixture = await render(PvCyclePage, {
      api: api({ currentCycle: null, createCycle: () => of(CYCLES[0]) }),
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['openNewCycle']();
    component['newName'].set('FY2026 Q4 count');
    component['setEnd'](new Date('2026-12-31'));
    component['createCycle']();

    fixture.detectChanges();
    await fixture.whenStable();

    expect(component['newOpen']()).toBe(false);
  });

  it('CreateCycle_WhenOneIsAlreadyOpen_SurfacesTheRefusal', async () => {
    const fixture = await render(PvCyclePage, {
      api: api({ currentCycle: null, createCycle: () => apiError(409, 'A cycle is already open.') }),
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['openNewCycle']();
    component['newName'].set('Second cycle');
    component['setEnd'](new Date('2026-12-31'));
    component['createCycle']();

    fixture.detectChanges();
    await fixture.whenStable();

    expect(component['newOpen']()).toBe(true);
    expect(component['busy']()).toBe(false);
  });

  it('CloseMessage_SaysTheNumbersAreFrozen', async () => {
    const fixture = await render(PvCyclePage, { api: api(), capabilities: MANAGER });

    const message = fixture.componentInstance['closeMessage']();

    expect(message).toContain('30 of 120');

    // Closing is what makes the completion report final; anything unverified
    // stays that way in the record.
    expect(message).toContain('freezes');
  });

  it('CloseCycle_ClosesTheActiveOne', async () => {
    const closeCycle = vi.fn(() => of(undefined));

    const fixture = await render(PvCyclePage, {
      api: api({ closeCycle }),
      capabilities: MANAGER,
    });

    fixture.componentInstance['closeCycle']();

    expect(closeCycle).toHaveBeenCalledWith(4);
  });

  it('CloseCycle_WithNoActiveCycle_DoesNothing', async () => {
    const closeCycle = vi.fn(() => of(undefined));

    const fixture = await render(PvCyclePage, {
      api: api({ currentCycle: null, closeCycle }),
      capabilities: MANAGER,
    });

    fixture.componentInstance['closeCycle']();

    expect(closeCycle).not.toHaveBeenCalled();
  });
});
