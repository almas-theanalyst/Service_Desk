import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { DxButtonModule } from 'devextreme-angular';

import { MovementsApi } from '../../core/api/api.contracts';
import type { MovementListItem } from '../../core/api/models';
import { Capabilities } from '../../core/auth/capabilities';
import { SessionService } from '../../core/auth/session.service';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';
import { AmsGridColumn, EntityGrid } from '../../shared/ui/entity-grid';
import { PageHeader } from '../../shared/ui/page-header';
import { MovementFormDialog } from './movement-form-dialog';

/** A register row with courier and tracking number folded into one mono field. */
interface MovementRow extends MovementListItem {
  readonly courierLabel: string;
}

const COLUMNS: readonly AmsGridColumn[] = [
  { dataField: 'assetName', caption: 'Asset', kind: 'strong' },
  { dataField: 'fromLocationName', caption: 'From', width: 130 },
  { dataField: 'toLocationName', caption: 'To', width: 130 },
  { dataField: 'courierLabel', caption: 'Courier / tracking', width: 170, kind: 'mono' },
  // The shipped date is deliberately absent: the design's register answers
  // "where is it and can I receive it", and a seventh column pushes the action
  // that answers the second half off the right edge.
  { dataField: 'status', caption: 'Status', width: 120, kind: 'status' },
];

/**
 * Where every asset in transit actually is.
 *
 * "Receive" only appears on a shipment still `InTransit`, and only for someone
 * holding `movement.receive` — the same capability the server checks. The
 * button firing when the state is already settled would let a location get
 * "received" twice with nothing in the UI to say the second click did nothing.
 *
 * Receiving updates `Assets.CurrentLocationId` and appends an `AssetEvent` in
 * one transaction on the server; this screen's job is only to ask for that and
 * then trust `RefreshBus` to bring every other screen — the asset drawer, the
 * dashboard counters — back in line with it.
 */
@Component({
  selector: 'ams-movement-list-page',
  imports: [DxButtonModule, EntityGrid, MovementFormDialog, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ams-page-header title="Movements &amp; logistics" [count]="countLabel()">
      @if (canCreate()) {
        <dx-button
          type="default"
          stylingMode="contained"
          text="New movement"
          (onClick)="formOpen.set(true)"
        />
      }
    </ams-page-header>

    <ams-entity-grid
      [data]="rows()"
      [columns]="columns"
      [actions]="actions"
      statusField="status"
      [allowExport]="true"
      exportName="ams-movements"
      height="calc(100vh - 12rem)"
      noDataText="No shipments recorded yet."
    />

    <ams-movement-form-dialog [(visible)]="formOpen" />

    <ng-template #actions let-cell>
      @if (cell.data.status === 'InTransit' && canReceive()) {
        <dx-button stylingMode="outlined" text="Receive" (onClick)="receive(cell.data)" />
      }
    </ng-template>
  `,
})
export class MovementListPage {
  private readonly movements = inject(MovementsApi);
  private readonly refresh = inject(RefreshBus);
  private readonly session = inject(SessionService);
  private readonly toast = inject(ToastService);

  protected readonly columns = COLUMNS;

  private readonly listResource = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.movements.list(),
  });

  protected readonly rows = computed<readonly MovementRow[]>(() =>
    (this.listResource.value() ?? []).map((movement) => ({
      ...movement,
      courierLabel: [movement.courier, movement.trackingNumber].filter(Boolean).join(' · ') || '—',
    })),
  );

  protected readonly countLabel = computed(() => `${this.rows().length}`);

  protected readonly canReceive = computed(() => this.session.has(Capabilities.movementReceive));

  protected readonly canCreate = computed(() => this.session.has(Capabilities.movementCreate));

  protected readonly formOpen = signal(false);

  protected receive(row: MovementRow): void {
    this.movements.receive(row.id).subscribe({
      next: () => {
        this.toast.success('Shipment received — location updated');
        this.refresh.bump();
      },
      error: (error: unknown) => {
        this.toast.failure(error, 'The shipment could not be received.');
      },
    });
  }
}
