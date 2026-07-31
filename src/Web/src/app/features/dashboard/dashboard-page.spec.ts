import { NEVER } from 'rxjs';
import { describe, expect, it } from 'vitest';

import { EMPTY_DASHBOARD } from '../../testing/api-stubs';
import { render, text } from '../../testing/render';

import { DashboardPage } from './dashboard-page';

const SUMMARY = {
  ...EMPTY_DASHBOARD,
  totalAssets: 214,
  allocatedAssets: 168,
  openRequests: 12,
  pendingApprovals: 3,
  contractsExpiringSoon: 5,
  unregisteredDevices: 7,
};

/**
 * The first screen everybody opens.
 *
 * Asserted against the rendered text rather than the component's fields: a KPI
 * that computes correctly and renders nowhere is the same to a user as one that
 * computes wrongly.
 */
describe('DashboardPage', () => {
  it('WithSummary_RendersEveryKpiValue', async () => {
    const fixture = await render(DashboardPage, {
      api: { dashboard: { summary: SUMMARY } },
    });

    const rendered = text(fixture);

    expect(rendered).toContain('214');
    expect(rendered).toContain('168');
    expect(rendered).toContain('12');
    expect(rendered).toContain('5');
    expect(rendered).toContain('7');
  });

  it('WithSummary_LabelsEachNumber', async () => {
    const fixture = await render(DashboardPage, {
      api: { dashboard: { summary: SUMMARY } },
    });

    const rendered = text(fixture);

    // A row of bare numbers is a puzzle, not a dashboard.
    expect(rendered).toContain('Total assets');
    expect(rendered).toContain('Allocated');
    expect(rendered).toContain('Open tickets');
    expect(rendered).toContain('Contracts expiring');
    expect(rendered).toContain('Devices to review');
  });

  it('WithNoSummaryYet_ShowsPlaceholdersRatherThanZeroes', async () => {
    // Never-loaded and genuinely-zero are different facts. Rendering 0 while a
    // request is in flight tells somebody the estate is empty.
    const fixture = await render(DashboardPage, {
      api: { dashboard: { summary: () => NEVER } },
      settle: false,
    });

    expect(text(fixture)).toContain('—');
  });

  it('WithZeroes_RendersThemRatherThanHidingTheTiles', async () => {
    const fixture = await render(DashboardPage, {
      api: { dashboard: { summary: EMPTY_DASHBOARD } },
    });

    const rendered = text(fixture);

    // An empty estate is a real answer and the tiles still have to say it.
    expect(rendered).toContain('Total assets');
    expect(rendered).toContain('0');
  });
});
