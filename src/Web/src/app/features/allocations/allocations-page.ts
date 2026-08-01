import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { DxButtonModule } from 'devextreme-angular';

import { AllocationsApi } from '../../core/api/api.contracts';
import type { AllocationListItem, PendingApproval } from '../../core/api/models';
import { Capabilities } from '../../core/auth/capabilities';
import { SessionService } from '../../core/auth/session.service';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';
import { ApprovalCard } from '../../shared/ui/approval-card';
import { AmsGridColumn, EntityGrid } from '../../shared/ui/entity-grid';
import { PageHeader } from '../../shared/ui/page-header';

/** A register row with `isOverdue` folded into the word the status chip reads. */
interface AllocationRow extends AllocationListItem {
  readonly displayStatus: string;
}

const COLUMNS: readonly AmsGridColumn[] = [
  { dataField: 'assetNumber', caption: 'Asset #', width: 110, kind: 'mono' },
  { dataField: 'assetName', caption: 'Asset', kind: 'strong' },
  { dataField: 'employeeName', caption: 'Employee', width: 150 },
  { dataField: 'allocatedOnUtc', caption: 'Since', width: 120, kind: 'date' },
  { dataField: 'displayStatus', caption: 'Status', width: 150, kind: 'status' },
];

/**
 * Approvals above the register, never inside it.
 *
 * A request waiting on a decision is not another row among forty active
 * allocations — buried there it gets scrolled past. `ams-approval-card` puts it
 * above the fold and the register underneath is the settled record: what is
 * allocated, to whom, since when.
 *
 * `UX_Alloc_OneActivePerAsset` is a database constraint, not a client-side
 * guess: two approvers can race to approve the same asset, and the one who
 * loses gets SQL error 2601 from UX_AssetAllocation_OneActivePerAsset,
 * translated to a 409. That error is not a
 * generic failure — it means the asset moved out from under this approval — so
 * it is surfaced verbatim through `toast.failure` rather than swallowed behind
 * "something went wrong".
 */
@Component({
  selector: 'ams-allocations-page',
  imports: [ApprovalCard, DatePipe, DxButtonModule, EntityGrid, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ams-page-header title="Allocations &amp; returns" [count]="countLabel()" />

    @if (pending().length > 0) {
      <div class="approvals">
        @for (approval of pending(); track approval.id) {
          <ams-approval-card
            badge="Approval"
            [primary]="approval.assetName + ' → ' + approval.employeeName"
            [secondary]="'Requested ' + (approval.requestedOnUtc | date: 'd MMM yyyy')"
            acceptLabel="Approve"
            dismissLabel="Reject"
            (accepted)="approve(approval)"
            (dismissed)="reject(approval)"
          />
        }
      </div>
    }

    <ams-entity-grid
      [data]="rows()"
      [columns]="columns"
      [actions]="actions"
      statusField="displayStatus"
      [allowExport]="true"
      exportName="ams-allocations"
      height="calc(100vh - 16rem)"
      noDataText="No allocations recorded yet."
    />

    <ng-template #actions let-cell>
      @if (cell.data.status === 'ReturnRequested' && canReceive()) {
        <dx-button
          stylingMode="outlined"
          text="Receive return"
          (onClick)="receiveReturn(cell.data)"
        />
      }
    </ng-template>
  `,
  styles: `
    .approvals {
      display: flex;
      flex-direction: column;
      gap: 0.5625rem;
      margin-bottom: 1.125rem;
    }
  `,
})
export class AllocationsPage {
  private readonly allocations = inject(AllocationsApi);
  private readonly refresh = inject(RefreshBus);
  private readonly session = inject(SessionService);
  private readonly toast = inject(ToastService);

  protected readonly columns = COLUMNS;

  private readonly pendingResource = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.allocations.pending(),
  });

  private readonly listResource = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.allocations.list(),
  });

  protected readonly pending = computed<readonly PendingApproval[]>(
    () => this.pendingResource.value() ?? [],
  );

  protected readonly rows = computed<readonly AllocationRow[]>(() =>
    (this.listResource.value() ?? []).map((allocation) => ({
      ...allocation,
      displayStatus:
        allocation.isOverdue && allocation.status === 'Active' ? 'Overdue' : allocation.status,
    })),
  );

  protected readonly countLabel = computed(() => `${this.rows().length}`);

  protected readonly canReceive = computed(() => this.session.has(Capabilities.allocationApprove));

  protected approve(approval: PendingApproval): void {
    this.allocations.approve(approval.id).subscribe({
      next: () => {
        this.toast.success(`Approved — ${approval.assetName} allocated to ${approval.employeeName}.`);
        this.refresh.bump();
      },
      error: (error: unknown) => {
        this.toast.failure(error, 'This asset already has an active allocation.');
      },
    });
  }

  protected reject(approval: PendingApproval): void {
    this.allocations.reject(approval.id, { remarks: null }).subscribe({
      next: () => {
        this.toast.success('Request rejected.');
        this.refresh.bump();
      },
      error: (error: unknown) => {
        this.toast.failure(error, 'The request could not be rejected.');
      },
    });
  }

  protected receiveReturn(row: AllocationRow): void {
    this.allocations.receiveReturn(row.id).subscribe({
      next: () => {
        this.toast.success(`Return received — ${row.assetName} is back in stock.`);
        this.refresh.bump();
      },
      error: (error: unknown) => {
        this.toast.failure(error, 'The return could not be received.');
      },
    });
  }
}
