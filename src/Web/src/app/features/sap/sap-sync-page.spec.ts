import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { Capabilities } from '../../core/auth/capabilities';
import { apiError } from '../../testing/api-stubs';
import { gridData, render, rowActions } from '../../testing/render';

import { SapSyncPage } from './sap-sync-page';

const SUCCESS = {
  id: 1,
  direction: 'Inbound',
  syncType: 'AssetPull',
  outcome: 'Success',
  message: 'Applied 12 asset records; 0 matched nothing.',
  recordsProcessed: 12,
  recordsFailed: 0,
  startedOnUtc: '2026-07-31T02:00:00Z',
  attemptCount: 1,
};

const FAILED = {
  ...SUCCESS,
  id: 2,
  direction: 'Outbound',
  syncType: 'TransferPush',
  outcome: 'Failed',
  message: 'Transfer 88 has no SAP asset number.',
  recordsProcessed: 0,
  recordsFailed: 1,
};

const MANAGER = [Capabilities.sapManage];

function api(rows: unknown[], extra: Record<string, unknown> = {}) {
  return {
    sap: {
      logs: rows,
      summary: { pendingCount: 3, failedCount: 1, lastSuccessfulOnUtc: '2026-07-31T02:00:00Z' },
      ...extra,
    },
  };
}

describe('SapSyncPage', () => {
  it('WithLogs_PutsThemInTheGrid', async () => {
    const fixture = await render(SapSyncPage, {
      api: api([SUCCESS, FAILED]),
      capabilities: MANAGER,
    });

    const rows = gridData<{ syncType: string }>(fixture);

    expect(rows.map((row) => row.syncType)).toEqual(['AssetPull', 'TransferPush']);
  });

  it('FailedCount_CountsOnlyTheFailures', async () => {
    const fixture = await render(SapSyncPage, {
      api: api([SUCCESS, FAILED]),
      capabilities: MANAGER,
    });

    // The failures are the whole point of the log: an integration that only
    // records what worked cannot answer "why is that asset still not in SAP".
    expect(fixture.componentInstance['failedCount']()).toBe(1);
  });

  it('RunSync_PullsRatherThanDrains', async () => {
    const pull = vi.fn(() => of({ processed: 3, failed: 0, newWatermark: null }));
    const drain = vi.fn(() => of({ sent: 0, failed: 0 }));

    const fixture = await render(SapSyncPage, {
      api: api([SUCCESS], { pull, drain }),
      capabilities: MANAGER,
    });

    fixture.componentInstance['runSync']();

    // Inbound is what this screen's counts describe. The drain runs on its own
    // five-minute schedule and needs no prompting.
    expect(pull).toHaveBeenCalledOnce();
    expect(drain).not.toHaveBeenCalled();
  });

  it('RunSync_WhenSapIsUnreachable_StopsShowingItAsRunning', async () => {
    const fixture = await render(SapSyncPage, {
      api: api([SUCCESS], { pull: () => apiError(502, 'SAP returned 500.') }),
      capabilities: MANAGER,
    });

    const component = fixture.componentInstance;

    component['runSync']();

    fixture.detectChanges();
    await fixture.whenStable();

    // A button stuck on "running" after a failure is one nobody presses again.
    expect(component['running']()).toBe(false);
  });

  it('RunSync_WhenTheIntegrationIsSwitchedOff_SurfacesTheConflict', async () => {
    // The API answers 409 rather than pretending to run when Sap:Enabled is
    // false, which is the state a fresh environment is in.
    const fixture = await render(SapSyncPage, {
      api: api([SUCCESS], {
        pull: () => apiError(409, 'The SAP integration is switched off in configuration.'),
      }),
      capabilities: MANAGER,
    });

    fixture.componentInstance['runSync']();

    fixture.detectChanges();
    await fixture.whenStable();

    expect(fixture.componentInstance['running']()).toBe(false);
  });

  it('Retry_RequeuesThatLogEntry', async () => {
    const retry = vi.fn(() => of(undefined));

    const fixture = await render(SapSyncPage, {
      api: api([FAILED], { retry }),
      capabilities: MANAGER,
    });

    fixture.componentInstance['retry'](2);

    // Retrying re-queues rather than posting directly, so the record goes
    // through the same drain, batching and circuit breaker as everything else.
    expect(retry).toHaveBeenCalledWith(2);
  });

  it('WithNoFailures_HidesTheChipRatherThanShowingZero', async () => {
    const fixture = await render(SapSyncPage, {
      api: api([SUCCESS]),
      capabilities: MANAGER,
    });

    // Null, not 0: "0 failed" is a line somebody has to read to learn nothing.
    expect(fixture.componentInstance['failedCount']()).toBeNull();
  });

  it('AFailedSync_OffersRetry', async () => {
    const fixture = await render(SapSyncPage, { api: api([FAILED]), capabilities: MANAGER });

    expect(rowActions(fixture, FAILED).text).toContain('Retry');
  });

  it('ASuccessfulSync_OffersNoRetry', async () => {
    const fixture = await render(SapSyncPage, { api: api([SUCCESS]), capabilities: MANAGER });

    // Re-sending a row SAP already accepted is how the same asset arrives
    // twice; retry exists for the failures, not for reassurance.
    expect(rowActions(fixture, SUCCESS).buttons).toHaveLength(0);
  });
});
