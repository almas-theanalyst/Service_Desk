import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { DxButtonModule } from 'devextreme-angular';

import { SapApi } from '../../core/api/api.contracts';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';
import { AmsGridColumn, EntityGrid } from '../../shared/ui/entity-grid';
import { PageHeader } from '../../shared/ui/page-header';

const COLUMNS: readonly AmsGridColumn[] = [
  { dataField: 'startedOnUtc', caption: 'When', width: 130, kind: 'date' },
  { dataField: 'direction', caption: 'Direction', width: 100 },
  { dataField: 'syncType', caption: 'Type', width: 160, kind: 'strong' },
  { dataField: 'outcome', caption: 'Status', width: 110, kind: 'status' },
  { dataField: 'message', caption: 'Message' },
];

/**
 * The seam with S/4HANA, exposed as a log rather than a live connection.
 *
 * Inbound is a scheduled pull that upserts assets on the SAP asset number;
 * outbound is a queue driven by a status flag, never a call made inline while a
 * user waits — an asset edit that had to succeed against SAP synchronously would
 * make every save as slow and as fragile as the slowest external system in the
 * chain. "Run sync now" only queues the job; this screen is where its outcome,
 * eventually, shows up.
 *
 * Retry re-queues the same log entry rather than building a new one, so it is
 * safe to press twice — the worker on the other end either has not run yet or
 * already has, and retrying an already-succeeded row is a no-op, not a
 * duplicate post to SAP.
 */
@Component({
  selector: 'ams-sap-sync-page',
  imports: [DxButtonModule, EntityGrid, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ams-page-header title="SAP S/4HANA sync">
      @if (failedCount(); as count) {
        <span class="failed-chip">{{ count }} failed</span>
      }
      <dx-button
        type="default"
        stylingMode="contained"
        text="Run sync now"
        [disabled]="running()"
        (onClick)="runSync()"
      />
    </ams-page-header>

    <ams-entity-grid
      [data]="rows()"
      [columns]="columns"
      [actions]="actions"
      statusField="outcome"
      [allowExport]="true"
      exportName="ams-sap-sync"
      noDataText="No sync activity yet."
      height="calc(100vh - 12rem)"
    />

    <ng-template #actions let-cell>
      @if (cell.data.outcome === 'Failed') {
        <dx-button stylingMode="outlined" text="Retry" (onClick)="retry(cell.data.id)" />
      }
    </ng-template>
  `,
  styles: `
    .failed-chip {
      font-size: 0.75rem;
      font-weight: 600;
      color: var(--ams-danger);
      background: var(--ams-danger-soft);
      padding: 0.1875rem 0.625rem;
      border-radius: var(--ams-pill);
    }
  `,
})
export class SapSyncPage {
  private readonly sap = inject(SapApi);
  private readonly refresh = inject(RefreshBus);
  private readonly toast = inject(ToastService);

  protected readonly columns = COLUMNS;

  protected readonly running = signal(false);

  private readonly logs = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.sap.logs(false),
  });

  protected readonly rows = computed(() => this.logs.value() ?? []);

  protected readonly failedCount = computed(() => {
    const count = this.rows().filter((log) => log.outcome === 'Failed').length;
    return count > 0 ? count : null;
  });

  protected runSync(): void {
    this.running.set(true);

    // Pull first: inbound is what the screen's counts describe. The drain
    // runs on its own five-minute schedule and needs no prompting.
    this.sap.pull().subscribe({
      next: () => {
        this.running.set(false);
        this.toast.success('Sync queued.');
        this.refresh.bump();
      },
      error: (error: unknown) => {
        this.running.set(false);
        this.toast.failure(error, 'The sync could not be queued.');
      },
    });
  }

  protected retry(logId: number): void {
    this.sap.retry(logId).subscribe({
      next: () => {
        this.toast.success('Retry queued.');
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'The retry could not be queued.'),
    });
  }
}
