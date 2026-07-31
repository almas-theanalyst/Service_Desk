import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { apiError } from '../../testing/api-stubs';
import { render, text } from '../../testing/render';

import { DeviceHealthPage } from './device-health-page';

const HEALTHY = {
  assetId: 1,
  hostname: 'LT-0001',
  assetNumber: 'LAP-0001',
  cpuPercent: 12,
  memoryPercent: 30,
  systemDrivePercent: 40,
  uptimeHours: 12,
  loggedInUser: 'suresh.k',
  lastSeenOnUtc: '2026-07-31T08:00:00Z',
  isStale: false,
  alerts: [],
};

const IN_TROUBLE = {
  ...HEALTHY,
  assetId: 2,
  hostname: 'LT-0002',
  assetNumber: 'LAP-0002',
  systemDrivePercent: 97,
  memoryPercent: 91,
  isStale: true,
  alerts: ['System drive is 97% full.', 'Memory is 91% used.'],
};

const DISCOVERED = {
  id: 5,
  hostname: 'DT-UNKNOWN-17',
  serialNumber: 'MXL2340PQR',
  operatingSystem: 'Windows 11 Pro',
  status: 'Pending',
  lastSeenOnUtc: '2026-07-31T07:00:00Z',
};

const NO_DETAILS = { ...DISCOVERED, id: 6, serialNumber: null, operatingSystem: null };

function api(extra: Record<string, unknown> = {}) {
  return { devices: { health: [HEALTHY, IN_TROUBLE], discovered: [DISCOVERED], ...extra } };
}

describe('DeviceHealthPage', () => {
  it('WithHealthRows_RendersEachHost', async () => {
    const fixture = await render(DeviceHealthPage, { api: api() });

    const rendered = text(fixture);

    expect(rendered).toContain('LT-0001');
    expect(rendered).toContain('LT-0002');
  });

  it('Alerts_ComeFromTheServerRatherThanBeingRederived', async () => {
    const fixture = await render(DeviceHealthPage, { api: api() });

    // The device screen, the health report and the worker job that raises
    // tickets read the same evaluator. Three places disagreeing about what
    // "low disk" means teaches people to trust none of them.
    expect(text(fixture)).toContain('System drive is 97% full.');
  });

  it('AMachineWithNothingWrong_ShowsADashRatherThanNothing', async () => {
    const fixture = await render(DeviceHealthPage, {
      api: api({ health: [HEALTHY], discovered: [] }),
    });

    // An empty alerts cell reads as a rendering fault; a dash reads as "fine".
    expect(text(fixture)).toContain('—');
  });

  it('Severity_EscalatesWithTheReading', async () => {
    const fixture = await render(DeviceHealthPage, { api: api() });

    const rows = fixture.componentInstance['rows']();

    expect(rows[0].diskSeverity).toBe('ok');
    expect(rows[1].diskSeverity).toBe('danger');
  });

  it('DiscoveredQueue_AsksForPendingOnly', async () => {
    const discovered = vi.fn(() => of([DISCOVERED]));

    await render(DeviceHealthPage, {
      api: { devices: { health: [], discovered } },
    });

    // The server filters, so a machine somebody ignored cannot come back just
    // because the client forgot to exclude it.
    expect(discovered).toHaveBeenCalledWith(true);
  });

  it('Describe_WithMissingSerialAndOs_SaysSoRatherThanPrintingNull', async () => {
    const fixture = await render(DeviceHealthPage, { api: api() });

    const described = fixture.componentInstance['describe'](NO_DETAILS);

    // An agent that could not read the BIOS still reports, and "SN null" looks
    // like a bug rather than a machine that did not say.
    expect(described).toContain('no serial');
    expect(described).toContain('unknown OS');
  });

  it('OpenRegister_TargetsThatDevice', async () => {
    const fixture = await render(DeviceHealthPage, { api: api() });

    const component = fixture.componentInstance;

    component['openRegister'](DISCOVERED);

    expect(component['registering']()?.id).toBe(5);
  });

  it('Ignore_DismissesThatDevice', async () => {
    const ignore = vi.fn(() => of(undefined));

    const fixture = await render(DeviceHealthPage, { api: api({ ignore }) });

    fixture.componentInstance['ignore'](5);

    expect(ignore).toHaveBeenCalledWith(5);
  });

  it('Ignore_WhenRefused_LeavesItInTheQueue', async () => {
    const fixture = await render(DeviceHealthPage, {
      api: api({ ignore: () => apiError(404, 'Device not found.') }),
    });

    fixture.componentInstance['ignore'](5);

    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(fixture.componentInstance['discovered']()).toHaveLength(1);
  });

  it('OnRegistered_ClosesTheDialog', async () => {
    const fixture = await render(DeviceHealthPage, { api: api() });

    const component = fixture.componentInstance;

    component['openRegister'](DISCOVERED);
    component['onRegistered']();

    expect(component['registering']()).toBeNull();
  });

  it('WithNoMonitoredDevices_SaysSo', async () => {
    const fixture = await render(DeviceHealthPage, {
      api: { devices: { health: [], discovered: [] } },
    });

    expect(text(fixture)).toContain('No monitored devices');
  });
});
