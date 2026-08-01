import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { DxButtonModule } from 'devextreme-angular';

import { ContractsApi } from '../../core/api/api.contracts';
import type { ContractListItem } from '../../core/api/models';
import { Capabilities } from '../../core/auth/capabilities';
import { SessionService } from '../../core/auth/session.service';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';
import { AmsGridColumn, EntityGrid } from '../../shared/ui/entity-grid';
import { ConfirmDialog } from '../../shared/ui/confirm-dialog';
import { PageHeader } from '../../shared/ui/page-header';

import { ContractFormDialog } from './contract-form-dialog';

const COLUMNS: readonly AmsGridColumn[] = [
  { dataField: 'contractNumber', caption: 'Number', width: 120, kind: 'mono' },
  { dataField: 'contractName', caption: 'Name', kind: 'strong' },
  { dataField: 'contractType', caption: 'Type', width: 100 },
  { dataField: 'vendorName', caption: 'Vendor', width: 150 },
  { dataField: 'endDate', caption: 'Ends', width: 110, kind: 'date' },
  { dataField: 'contractValue', caption: 'Value', width: 120, kind: 'currency', alignment: 'right' },
];

/**
 * Every AMC, license, lease and support agreement, ranked by how soon it stops
 * being covered.
 *
 * The expiry badge is the reason this screen exists — a contract that lapses
 * silently leaves the assets under it unsupported with nothing in the UI
 * saying so until the vendor stops answering calls. `daysToExpiry` is a
 * threshold read (≤15 danger, ≤60 warning), not a domain status, so it is
 * rendered locally against the same tokens `ams-status-chip` uses rather than
 * through the chip itself: the chip's tone map is a vocabulary of real status
 * words shared by nine other screens ('Active', 'Open', 'Good', …), and
 * bending it to fit a per-contract day count — by adding contract-only keys,
 * or worse, borrowing 'Failed'/'Success' because their tone happens to line
 * up — would make that shared map lie about what every entry in it means.
 * The badge sits in the grid's trailing `[actions]` slot next to the renew
 * action, since both are about the same fact: this contract is running out.
 *
 * Renewal extends the end date by one calendar year rather than opening a
 * date picker. Every contract on this screen renews on an annual cadence (the
 * design's own sample data is AMC/License/Lease/Support agreements dated a
 * year apart), so a free-form date invites a fat-fingered year with no
 * warning, where a fixed extension confirmed through `ams-confirm-dialog`
 * states exactly what is about to change before it happens.
 */
@Component({
  selector: 'ams-contract-list-page',
  imports: [ConfirmDialog, ContractFormDialog, DxButtonModule, EntityGrid, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ams-page-header title="Contracts &amp; AMC" [count]="countLabel()">
      @if (canManage()) {
        <dx-button
          type="default"
          stylingMode="contained"
          icon="plus"
          text="New contract"
          (onClick)="formOpen.set(true)"
        />
      }
    </ams-page-header>

    <ams-entity-grid
      [data]="rows()"
      [columns]="columns"
      [actions]="actions"
      [actionsWidth]="230"
      [allowExport]="true"
      exportName="ams-contracts"
      height="calc(100vh - 12rem)"
      noDataText="No contracts on file."
    />

    <ng-template #actions let-cell>
      <div class="expiry-cell">
        <span class="expiry-badge" [class]="toneClass(cell.data.daysToExpiry)">
          {{ expiryLabel(cell.data.daysToExpiry) }}
        </span>
        @if (canManage()) {
          <dx-button stylingMode="text" text="Renew" (onClick)="openRenew(cell.data)" />
          <dx-button stylingMode="text" text="Edit" (onClick)="openEdit(cell.data)" />
          <dx-button stylingMode="text" text="Delete" (onClick)="openDelete(cell.data)" />
        }
      </div>
    </ng-template>

    <ams-contract-form-dialog
      [(visible)]="formOpen"
      [contractId]="editTarget()"
      (created)="page.reload()"
      (saved)="page.reload()"
    />

    <ams-confirm-dialog
      [(visible)]="deleteVisible"
      title="Delete this contract?"
      [message]="deleteMessage()"
      confirmLabel="Delete contract"
      (confirmed)="confirmDelete()"
    />

    <ams-confirm-dialog
      [(visible)]="renewVisible"
      title="Renew contract"
      [message]="renewMessage()"
      confirmLabel="Renew contract"
      (confirmed)="confirmRenew()"
    />
  `,
  styles: `
    .expiry-cell {
      display: flex;
      align-items: center;
      justify-content: flex-end;
      gap: 0.5rem;
    }

    .expiry-badge {
      display: inline-flex;
      align-items: center;
      padding: 0.1875rem 0.625rem;
      border-radius: var(--ams-pill);
      font-size: 0.65625rem;
      font-weight: 600;
      white-space: nowrap;
    }

    .expiry-badge--danger {
      color: var(--ams-danger);
      background: var(--ams-danger-soft);
    }

    .expiry-badge--warn {
      color: var(--ams-warn);
      background: var(--ams-warn-soft);
    }

    .expiry-badge--ok {
      color: var(--ams-ok);
      background: var(--ams-ok-soft);
    }
  `,
})
export class ContractListPage {
  private readonly contracts = inject(ContractsApi);
  private readonly refresh = inject(RefreshBus);
  private readonly session = inject(SessionService);
  private readonly toast = inject(ToastService);

  protected readonly columns = COLUMNS;

  protected readonly formOpen = signal(false);

  protected readonly renewVisible = signal(false);

  protected readonly renewTarget = signal<ContractListItem | null>(null);

  protected readonly editTarget = signal<number | null>(null);

  protected readonly deleteVisible = signal(false);

  protected readonly deleteTarget = signal<ContractListItem | null>(null);

  protected readonly page = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.contracts.list(),
  });

  protected readonly rows = computed<readonly ContractListItem[]>(() => this.page.value() ?? []);

  protected readonly countLabel = computed(() => `${this.rows().length}`);

  protected readonly canManage = computed(() => this.session.has(Capabilities.contractManage));

  protected readonly renewMessage = computed(() => {
    const target = this.renewTarget();

    if (!target) {
      return '';
    }

    return `${target.contractName} currently ends ${target.endDate}. Renewing extends it to ${this.addOneYear(target.endDate)} and cannot be undone from this screen.`;
  });

  protected toneClass(daysToExpiry: number): string {
    if (daysToExpiry <= 15) {
      return 'expiry-badge expiry-badge--danger';
    }

    if (daysToExpiry <= 60) {
      return 'expiry-badge expiry-badge--warn';
    }

    return 'expiry-badge expiry-badge--ok';
  }

  protected expiryLabel(daysToExpiry: number): string {
    return daysToExpiry < 0 ? `${Math.abs(daysToExpiry)}d overdue` : `${daysToExpiry} days`;
  }

  protected openEdit(contract: ContractListItem): void {
    this.editTarget.set(contract.id);
    this.formOpen.set(true);
  }

  /**
   * Asks before deleting, and says what is lost.
   *
   * Deleting a contract is the one destructive action on this screen: the
   * coverage rows go with it, so an asset that was under warranty stops
   * appearing in the expiry report with no trace of why.
   */
  protected openDelete(contract: ContractListItem): void {
    this.deleteTarget.set(contract);
    this.deleteVisible.set(true);
  }

  protected deleteMessage = computed(() => {
    const target = this.deleteTarget();

    return target === null
      ? ''
      : `${target.contractName} and its asset coverage will be removed. Assets it covered stop appearing in the expiry report.`;
  });

  protected confirmDelete(): void {
    const target = this.deleteTarget();

    if (target === null) {
      return;
    }

    this.contracts.delete(target.id).subscribe({
      next: () => {
        this.toast.success(`${target.contractName} deleted.`);
        this.deleteTarget.set(null);
        this.page.reload();
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'The contract could not be deleted.'),
    });
  }

  protected openRenew(contract: ContractListItem): void {
    this.renewTarget.set(contract);
    this.renewVisible.set(true);
  }

  protected confirmRenew(): void {
    const target = this.renewTarget();

    if (!target) {
      return;
    }

    const newEndDate = this.addOneYear(target.endDate);

    this.contracts.renew(target.id, newEndDate).subscribe({
      next: () => {
        this.toast.success(`${target.contractName} renewed to ${newEndDate}`);
        this.refresh.bump();
      },
      error: (error: unknown) => {
        this.toast.failure(error, 'The contract could not be renewed.');
      },
    });
  }

  private addOneYear(dateIso: string): string {
    const date = new Date(dateIso);
    date.setUTCFullYear(date.getUTCFullYear() + 1);
    return date.toISOString().slice(0, 10);
  }
}
