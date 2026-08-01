import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { DxButtonModule } from 'devextreme-angular';

import { TransfersApi } from '../../core/api/api.contracts';
import type { TransferListItem } from '../../core/api/models';
import { Capabilities } from '../../core/auth/capabilities';
import { SessionService } from '../../core/auth/session.service';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';
import { AmsGridColumn, EntityGrid } from '../../shared/ui/entity-grid';
import { PageHeader } from '../../shared/ui/page-header';

import { TransferFormDialog } from './transfer-form-dialog';

const COLUMNS: readonly AmsGridColumn[] = [
  { dataField: 'assetNumber', caption: 'Asset #', width: 110, kind: 'mono' },
  { dataField: 'assetName', caption: 'Asset', kind: 'strong' },
  { dataField: 'transferType', caption: 'Type', width: 120 },
  { dataField: 'from', caption: 'From', width: 140 },
  { dataField: 'to', caption: 'To', width: 140 },
  { dataField: 'status', caption: 'Status', width: 120, kind: 'status' },
];

/**
 * Transfer requests, from raise to complete.
 *
 * Approve and reject only ever appear on a `Requested` row and complete only on
 * an `Approved` one, so the grid never offers a move the state machine would
 * refuse — except `complete`, which stays a real server round trip even though
 * the button is already hidden once a row is not `Approved`. The row on screen
 * can be a version behind by the time the click lands (someone else rejected it
 * a second ago), so the server checks again and refuses, and that refusal surfaces as `toast.failure` rather than a silent
 * no-op, because a stale grid should not read as a working button.
 *
 * On success the toast says the mappings moved and the SAP sync is queued, not
 * "completed" — the transfer changed the asset's holder/location/branch record
 * immediately, but SAP only sees it once the background push runs.
 */
@Component({
  selector: 'ams-transfer-list-page',
  imports: [DxButtonModule, EntityGrid, PageHeader, TransferFormDialog],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ams-page-header title="Transfer requests" [count]="countLabel()">
      @if (canApprove()) {
        <dx-button
          type="default"
          stylingMode="contained"
          icon="plus"
          text="New transfer"
          (onClick)="formOpen.set(true)"
        />
      }
    </ams-page-header>

    <ams-entity-grid
      [data]="rows()"
      [columns]="columns"
      [actions]="canApprove() ? actions : null"
      [actionsWidth]="190"
      statusField="status"
      [allowExport]="true"
      exportName="ams-transfers"
      height="calc(100vh - 12rem)"
      noDataText="No transfer requests yet."
    />

    <ng-template #actions let-cell>
      <div class="row-actions">
        @if (cell.data.status === 'Requested') {
          <dx-button
            stylingMode="contained"
            type="default"
            text="Approve"
            (onClick)="approve(cell.data)"
          />
          <dx-button stylingMode="outlined" text="Reject" (onClick)="reject(cell.data)" />
        }
        @if (cell.data.status === 'Approved') {
          <dx-button stylingMode="outlined" text="Complete" (onClick)="complete(cell.data)" />
        }
      </div>
    </ng-template>

    <ams-transfer-form-dialog [(visible)]="formOpen" (created)="list.reload()" />
  `,
  styles: `
    .row-actions {
      display: flex;
      gap: 0.375rem;
      justify-content: flex-end;
      flex-wrap: wrap;
    }
  `,
})
export class TransferListPage {
  private readonly transfers = inject(TransfersApi);
  private readonly refresh = inject(RefreshBus);
  private readonly session = inject(SessionService);
  private readonly toast = inject(ToastService);

  protected readonly columns = COLUMNS;

  protected readonly formOpen = signal(false);

  /** The one capability that gates every write on this screen — raise, approve, reject, complete. */
  protected readonly canApprove = computed(() => this.session.has(Capabilities.transferApprove));

  protected readonly list = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.transfers.list(),
  });

  protected readonly rows = computed<readonly TransferListItem[]>(() => this.list.value() ?? []);

  protected readonly countLabel = computed(() => {
    const count = this.list.value()?.length;
    return count === undefined ? null : `${count}`;
  });

  protected approve(transfer: TransferListItem): void {
    this.transfers.approve(transfer.id).subscribe({
      next: () => {
        this.toast.success(`${transfer.assetNumber} transfer approved`);
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'That transfer could not be approved.'),
    });
  }

  protected reject(transfer: TransferListItem): void {
    // The server requires a reason, and rightly: a rejected transfer with no
    // stated cause is a decision nobody can answer questions about later.
    this.transfers.reject(transfer.id, 'Rejected from the transfer register').subscribe({
      next: () => {
        this.toast.success(`${transfer.assetNumber} transfer rejected`);
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'That transfer could not be rejected.'),
    });
  }

  protected complete(transfer: TransferListItem): void {
    this.transfers.complete(transfer.id).subscribe({
      next: () => {
        this.toast.success(`${transfer.assetNumber} mappings moved — SAP sync queued`);
        this.refresh.bump();
      },
      error: (error: unknown) =>
        this.toast.failure(error, 'That transfer has not been approved yet.'),
    });
  }
}
