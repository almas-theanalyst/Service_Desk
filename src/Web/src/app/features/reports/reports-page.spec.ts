import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { Capabilities } from '../../core/auth/capabilities';
import { gridData, render, text } from '../../testing/render';

import { ReportsPage } from './reports-page';

const PENDING_VERIFICATION = [
  {
    assetId: 1,
    assetNumber: 'LAP-0001',
    assetName: 'Latitude',
    locationName: 'Head Office',
    holderName: null,
    lastVerifiedOnUtc: null,
  },
];

const COMPLETION = [
  { locationId: 1, locationName: 'Head Office', totalAssets: 4, verifiedAssets: 1, completionPercent: 25 },
];

const VIEWER = [Capabilities.reportView, Capabilities.deviceView];

function api(extra: Record<string, unknown> = {}) {
  return {
    reports: {
      pendingVerification: PENDING_VERIFICATION,
      verificationCompletion: COMPLETION,
      ...extra,
    },
  };
}

describe('ReportsPage', () => {
  it('OnOpen_ShowsTheFirstReportOnly', async () => {
    const fixture = await render(ReportsPage, { api: api(), capabilities: VIEWER });

    const component = fixture.componentInstance;

    expect(component['selectedIndex']()).toBe(0);
    expect(component['selected']().key).toBe('pv-pending');
  });

  it('OnOpen_LoadsOneReportRatherThanAllOfThem', async () => {
    const pendingVerification = vi.fn(() => of(PENDING_VERIFICATION));
    const ageing = vi.fn(() => of([]));

    await render(ReportsPage, {
      api: { reports: { pendingVerification, ageing, verificationCompletion: COMPLETION } },
      capabilities: VIEWER,
    });

    // These are branch-scoped Dapper queries over six schemas. Firing all
    // eleven on open spends a second of database time to show ten nobody
    // asked for.
    expect(pendingVerification).toHaveBeenCalledOnce();
    expect(ageing).not.toHaveBeenCalled();
  });

  it('ChangingTab_LoadsThatReport', async () => {
    const verificationCompletion = vi.fn(() => of(COMPLETION));

    const fixture = await render(ReportsPage, {
      api: { reports: { pendingVerification: PENDING_VERIFICATION, verificationCompletion } },
      capabilities: VIEWER,
    });

    fixture.componentInstance['onTabChange'](1);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(fixture.componentInstance['selected']().key).toBe('pv-completion');
    expect(verificationCompletion).toHaveBeenCalledOnce();
  });

  it('ChangingTab_ToNull_KeepsTheCurrentReport', async () => {
    const fixture = await render(ReportsPage, { api: api(), capabilities: VIEWER });

    fixture.componentInstance['onTabChange'](null);

    // dx-tabs emits null while it settles; treating that as a selection would
    // blank the screen mid-click.
    expect(fixture.componentInstance['selectedIndex']()).toBe(0);
  });

  it('EachReport_CarriesItsOwnColumns', async () => {
    const fixture = await render(ReportsPage, { api: api(), capabilities: VIEWER });

    const component = fixture.componentInstance;

    const pending = component['selected']().columns.map((column) => column.dataField);

    component['onTabChange'](1);

    const completion = component['selected']().columns.map((column) => column.dataField);

    // A grid rendering "some rows" cannot label a column, format a currency or
    // sort a date, which is why there is no generic report view.
    expect(pending).not.toEqual(completion);
    expect(completion).toContain('completionPercent');
  });

  it('AReportWithAChart_DeclaresWhichFieldsToPlot', async () => {
    const fixture = await render(ReportsPage, { api: api(), capabilities: VIEWER });

    const component = fixture.componentInstance;

    // The outstanding list is one row per asset — a chart of it is a picture
    // of a table. Completion per branch is a bar worth drawing.
    expect(component['selected']().chart).toBeUndefined();

    component['onTabChange'](1);

    expect(component['selected']().chart?.valueField).toBe('completionPercent');
  });

  it('Rows_ReachTheGrid', async () => {
    const fixture = await render(ReportsPage, { api: api(), capabilities: VIEWER });

    expect(gridData(fixture)).toHaveLength(1);
  });

  it('ParameterisedReports_DeclareWhichControlTheyTake', async () => {
    const fixture = await render(ReportsPage, { api: api(), capabilities: VIEWER });

    const specs = fixture.componentInstance['specs'];

    expect(specs.find((spec) => spec.key === 'idle-assets')?.takesDays).toBe('idle');
    expect(specs.find((spec) => spec.key === 'expiry-due')?.takesDays).toBe('expiry');
  });

  it('IdleReport_PassesTheChosenWindow', async () => {
    const idleAssets = vi.fn(() => of([]));

    const fixture = await render(ReportsPage, {
      api: { reports: { pendingVerification: PENDING_VERIFICATION, idleAssets } },
      capabilities: VIEWER,
    });

    const component = fixture.componentInstance;
    const index = component['specs'].findIndex((spec) => spec.key === 'idle-assets');

    component['onTabChange'](index);
    component['idleDays'].set(30);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(idleAssets).toHaveBeenLastCalledWith(30);
  });

  it('EveryReport_SaysWhatItIsFor', async () => {
    const fixture = await render(ReportsPage, { api: api(), capabilities: VIEWER });

    // A report nobody knows the purpose of gets read once and never opened
    // again, so each names the action somebody takes after reading it.
    for (const spec of fixture.componentInstance['specs']) {
      expect(spec.purpose.length).toBeGreaterThan(10);
    }
  });

  it('Header_RendersTheSelectedReportTitle', async () => {
    const fixture = await render(ReportsPage, { api: api(), capabilities: VIEWER });

    expect(text(fixture)).toContain('Verification outstanding');
  });

  it('EveryTab_CarriesTheTextDxTabsActuallyRenders', async () => {
    const fixture = await render(ReportsPage, { api: {} });

    const tabs = fixture.componentInstance['tabItems'];

    // dx-tabs renders `item.text` and ignores `displayExpr`, which is how this
    // page shipped with a row of tabs that had no words on them. Clicking one
    // still changed the report; nothing said which report you were on, or what
    // any of the others were.
    expect(tabs.length).toBeGreaterThan(0);

    for (const tab of tabs) {
      expect(tab.text, tab.key).toBeTruthy();
    }
  });

  it('EveryTab_IsNamedAfterTheReportItSelects', async () => {
    const fixture = await render(ReportsPage, { api: {} });

    const tabs = fixture.componentInstance['tabItems'];
    const specs = fixture.componentInstance['specs'];

    // Same order and same words, so the tab strip and the heading under it
    // cannot disagree about what is on screen.
    expect(tabs.map((tab) => tab.text)).toEqual(specs.map((spec) => spec.title));
  });
});
