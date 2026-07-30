import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { DxButtonModule, DxProgressBarModule } from 'devextreme-angular';

import { DevicesApi } from '../../core/api/api.contracts';
import type { DeviceHealthItem } from '../../core/api/models';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';
import { ApprovalCard } from '../../shared/ui/approval-card';
import { EmptyState } from '../../shared/ui/empty-state';
import { PageHeader } from '../../shared/ui/page-header';

/** Severity a metric reads at, and the token that colours it. */
type Severity = 'ok' | 'warn' | 'danger';

interface HealthRow extends DeviceHealthItem {
  readonly cpuSeverity: Severity;
  readonly memorySeverity: Severity;
  readonly diskSeverity: Severity;
  readonly alerts: readonly string[];
}

const TOKEN: Readonly<Record<Severity, string>> = {
  ok: 'var(--ams-ok)',
  warn: 'var(--ams-warn)',
  danger: 'var(--ams-danger)',
};

function severityOf(value: number, warnAt: number, dangerAt: number): Severity {
  if (value >= dangerAt) {
    return 'danger';
  }

  if (value >= warnAt) {
    return 'warn';
  }

  return 'ok';
}

/**
 * The fleet as the discovery agent sees it, not as the register describes it.
 *
 * Two lists, deliberately kept apart. The top one is devices the agent has never
 * matched to an asset — by BIOS serial, then by hostname — and nothing happens to
 * them until a person looks: "Register as asset" is the only path that creates a
 * row in the asset register, because the agent inventories machines, it does not
 * decide the organisation owns them. The bottom one is health for machines that
 * are already assets, which the agent is trusted to keep current on its own.
 *
 * That trust has a boundary: the agent overwrites specs and health readings and
 * nothing else. It never touches who holds an asset, what status it is in, or
 * anything financial — those change through the workflows that own them, with
 * the approvals and audit trail this feed does not have.
 */
@Component({
  selector: 'ams-device-health-page',
  imports: [ApprovalCard, DxButtonModule, DxProgressBarModule, EmptyState, PageHeader],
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
    stream: () => this.devices.discovered(),
  });

  private readonly healthResource = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.devices.health(),
  });

  protected readonly discovered = computed(() =>
    (this.discoveredResource.value() ?? []).filter((device) => device.status === 'Pending'),
  );

  protected readonly rows = computed<readonly HealthRow[]>(() =>
    (this.healthResource.value() ?? []).map((device) => {
      const cpuSeverity = severityOf(device.cpuPercent, 75, 90);
      const memorySeverity = severityOf(device.memoryPercent, 70, 85);
      const diskSeverity = severityOf(device.diskPercent, 75, 90);

      const alerts: string[] = [];

      if (diskSeverity === 'danger') {
        alerts.push('Low disk');
      }

      if (memorySeverity === 'danger') {
        alerts.push('High memory');
      }

      if (device.isStale) {
        alerts.push('Stale — 7+ days');
      }

      return { ...device, cpuSeverity, memorySeverity, diskSeverity, alerts };
    }),
  );

  protected colorOf(severity: Severity): string {
    return TOKEN[severity];
  }

  protected registerDiscovered(deviceId: number): void {
    this.devices.registerDiscovered(deviceId).subscribe({
      next: () => {
        this.toast.success('Device queued for registration.');
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'The device could not be registered.'),
    });
  }

  protected ignoreDiscovered(deviceId: number): void {
    this.devices.ignoreDiscovered(deviceId).subscribe({
      next: () => {
        this.toast.success('Device ignored.');
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'The device could not be ignored.'),
    });
  }

  protected raiseTicket(deviceId: number): void {
    this.devices.raiseTicket(deviceId).subscribe({
      next: () => {
        this.toast.success('Ticket raised.');
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'The ticket could not be raised.'),
    });
  }
}
