import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { DxButtonModule, DxProgressBarModule } from 'devextreme-angular';

import { DevicesApi } from '../../core/api/api.contracts';
import type { DeviceRow, DiscoveredDeviceRow } from '../../core/api/models';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';
import { ApprovalCard } from '../../shared/ui/approval-card';
import { EmptyState } from '../../shared/ui/empty-state';
import { PageHeader } from '../../shared/ui/page-header';
import { RegisterDeviceDialog } from './register-device-dialog';

/** Severity a metric reads at, and the token that colours it. */
type Severity = 'ok' | 'warn' | 'danger';

/** A health reading with the presentation the bars need alongside it. */
interface HealthRow extends DeviceRow {
  readonly cpuSeverity: Severity;
  readonly memorySeverity: Severity;
  readonly diskSeverity: Severity;
}

const TOKEN: Readonly<Record<Severity, string>> = {
  ok: 'var(--ams-ok)',
  warn: 'var(--ams-warn)',
  danger: 'var(--ams-danger)',
};

/**
 * Colours a bar.
 *
 * These are presentation thresholds and nothing else. What actually counts as
 * an alert is decided on the server — the row arrives with its `alerts` already
 * populated — because a screen that re-derives them drifts from the report and
 * the worker job that raise tickets off the same readings.
 */
function severityOf(value: number, warnAt: number, dangerAt: number): Severity {
  if (value >= dangerAt) {
    return 'danger';
  }

  return value >= warnAt ? 'warn' : 'ok';
}

/**
 * The fleet as the discovery agent sees it, not as the register describes it.
 *
 * Two lists, deliberately kept apart. The top one is machines the agent could
 * not match to an asset — by BIOS serial, then by hostname — and nothing happens
 * to them until a person decides: link to an asset that already exists, register
 * as a new one, or ignore. The agent inventories machines; it does not decide
 * the organisation owns them.
 *
 * The bottom one is health for machines that are already assets, which the agent
 * is trusted to keep current. That trust has a boundary: it overwrites specs and
 * readings and nothing else — never who holds an asset, what status it is in, or
 * anything financial.
 */
@Component({
  selector: 'ams-device-health-page',
  imports: [
    ApprovalCard,
    DatePipe,
    DxButtonModule,
    DxProgressBarModule,
    EmptyState,
    PageHeader,
    RegisterDeviceDialog,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './device-health-page.html',
  styleUrl: './device-health-page.scss',
})
export class DeviceHealthPage {
  private readonly devices = inject(DevicesApi);
  private readonly refresh = inject(RefreshBus);
  private readonly toast = inject(ToastService);

  private readonly discoveredResource = rxResource({
    params: () => this.refresh.version(),
    // Pending only: the server filters, so an ignored machine cannot come back
    // just because the client forgot to exclude it.
    stream: () => this.devices.discovered(true),
  });

  private readonly healthResource = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.devices.health(),
  });

  /** The device the register dialog is open for, if any. */
  protected readonly registering = signal<DiscoveredDeviceRow | null>(null);

  protected readonly discovered = computed<readonly DiscoveredDeviceRow[]>(
    () => this.discoveredResource.value() ?? [],
  );

  protected readonly rows = computed<readonly HealthRow[]>(() =>
    (this.healthResource.value() ?? []).map((device) => ({
      ...device,
      cpuSeverity: severityOf(device.cpuPercent, 75, 90),
      memorySeverity: severityOf(device.memoryPercent, 70, 85),
      diskSeverity: severityOf(device.systemDrivePercent, 75, 90),
    })),
  );

  protected colorOf(severity: Severity): string {
    return TOKEN[severity];
  }

  protected describe(device: DiscoveredDeviceRow): string {
    // Serial and OS are both optional — an agent that could not read the BIOS
    // still reports, and a row reading "SN null" looks like a bug rather than a
    // machine that did not say.
    return [device.hostname, device.serialNumber ?? 'no serial', device.operatingSystem ?? 'unknown OS'].join(
      ' · ',
    );
  }

  protected openRegister(device: DiscoveredDeviceRow): void {
    this.registering.set(device);
  }

  protected closeRegister(): void {
    this.registering.set(null);
  }

  protected onRegistered(): void {
    this.registering.set(null);
    this.toast.success('Device registered as an asset.');
    this.refresh.bump();
  }

  protected ignore(deviceId: number): void {
    this.devices.ignore(deviceId).subscribe({
      next: () => {
        this.toast.success('Device ignored.');
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'The device could not be ignored.'),
    });
  }
}
