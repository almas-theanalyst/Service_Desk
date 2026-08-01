import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { DxButtonModule, DxSelectBoxModule } from 'devextreme-angular';

import { AppAccessApi, OrganizationApi } from '../../core/api/api.contracts';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';
import { AmsGridColumn, EntityGrid } from '../../shared/ui/entity-grid';
import { PageHeader } from '../../shared/ui/page-header';

const COLUMNS: readonly AmsGridColumn[] = [
  { dataField: 'employeeName', caption: 'Employee', kind: 'strong' },
  { dataField: 'applicationName', caption: 'Application', width: 150 },
  { dataField: 'appLogin', caption: 'App login', width: 150, kind: 'mono' },
  { dataField: 'grantedOn', caption: 'Granted', width: 120, kind: 'date' },
  { dataField: 'statusLabel', caption: 'Status', width: 150, allowSorting: false },
];

/**
 * Who can sign into which line-of-business application, and since when.
 *
 * The grid never loses a row: revoking sets `RevokedOn` on the existing grant
 * rather than removing it (`AppAccessApi.revoke`), because this list doubles as
 * the offboarding record — "what did this person have access to, and when was
 * it taken away" has to survive the taking-away to be answerable.
 *
 * A second active grant for the same employee and application is rejected by a
 * filtered unique index on the server, not pre-checked here: two admins granting
 * the same access within the same second is exactly the race a client-side check
 * cannot close, so the failure is surfaced rather than prevented.
 */
@Component({
  selector: 'ams-app-access-page',
  imports: [DxButtonModule, DxSelectBoxModule, EntityGrid, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ams-page-header title="Application access" [count]="countLabel()" />

    <div class="ams-toolbar">
      <dx-select-box
        class="toolbar__field"
        [items]="employeeItems()"
        displayExpr="fullName"
        valueExpr="id"
        placeholder="Employee…"
        [value]="employeeId()"
        (valueChange)="employeeId.set($event)"
        [showDataBeforeSearch]="false"
      />
      <dx-select-box
        class="toolbar__field"
        [items]="applicationItems()"
        displayExpr="applicationName"
        valueExpr="id"
        placeholder="Application…"
        [value]="applicationId()"
        (valueChange)="applicationId.set($event)"
        [showDataBeforeSearch]="false"
      />
      <dx-button
        type="default"
        stylingMode="contained"
        text="Grant access"
        [disabled]="busy() || employeeId() === null || applicationId() === null"
        (onClick)="grant()"
      />
    </div>

    <ams-entity-grid
      [data]="rows()"
      [columns]="columns"
      [actions]="actions"
      statusField="state"
      [allowExport]="true"
      exportName="ams-app-access"
      noDataText="No application access granted yet."
    />

    <ng-template #actions let-cell>
      @if (!cell.data.revokedOnUtc) {
        <dx-button stylingMode="outlined" text="Revoke" (onClick)="revoke(cell.data.id)" />
      }
    </ng-template>
  `,
  styles: `
    /* Fixed-width pickers rather than the growing field: two of them side by
       side read better at a stable width than stretched across the row. */
    .toolbar__field {
      width: 15rem;
    }
  `,
})
export class AppAccessPage {
  private readonly appAccess = inject(AppAccessApi);
  private readonly organization = inject(OrganizationApi);
  private readonly refresh = inject(RefreshBus);
  private readonly toast = inject(ToastService);

  protected readonly columns = COLUMNS;

  protected readonly employeeId = signal<number | null>(null);

  protected readonly applicationId = signal<number | null>(null);

  protected readonly busy = signal(false);

  private readonly grantsResource = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.appAccess.grants(),
  });

  private readonly employees = rxResource({
    stream: () => this.organization.employees(),
  });

  /**
   * Applications come from the organisation module, not the access one.
   *
   * The list is master data — the same rows the org screen maintains — so
   * serving it from two places would be two places to keep in step.
   */
  private readonly applications = rxResource({
    stream: () => this.organization.applications(),
  });

  /** Mutable copies: `dx-select-box` types `items` as `any[]`, the clients return readonly. */
  protected readonly employeeItems = computed(() => [...(this.employees.value() ?? [])]);

  protected readonly applicationItems = computed(() => [...(this.applications.value() ?? [])]);

  protected readonly rows = computed(() =>
    (this.grantsResource.value() ?? []).map((grant) => ({
      ...grant,
      statusLabel: grant.revokedOnUtc ? `Revoked ${this.formatDate(grant.revokedOnUtc)}` : 'Active',
      // What the chip row filters on. `statusLabel` carries the revocation date
      // for the reader's benefit, which makes every revoked grant its own
      // distinct value — a filter offering "Revoked 3 Mar 2026" as a category is
      // one chip per row and no way to ask the question people actually ask.
      state: grant.revokedOnUtc ? 'Revoked' : 'Active',
    })),
  );

  protected readonly countLabel = computed(() => {
    const total = this.grantsResource.value()?.length;
    return total === undefined ? null : `${total}`;
  });

  protected grant(): void {
    const employeeId = this.employeeId();
    const applicationId = this.applicationId();

    if (employeeId === null || applicationId === null) {
      return;
    }

    this.busy.set(true);

    // No per-application login id: this screen grants access, and the
    // account name in the target system is captured where that system is
    // administered rather than guessed here.
    this.appAccess.grant({ employeeId, applicationId, applicationLoginId: null }).subscribe({
      next: () => {
        this.busy.set(false);
        this.employeeId.set(null);
        this.applicationId.set(null);
        this.toast.success('Access granted.');
        this.refresh.bump();
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.toast.failure(
          error,
          'That employee already has active access to this application.',
        );
      },
    });
  }

  protected revoke(grantId: number): void {
    this.appAccess.revoke(grantId).subscribe({
      next: () => {
        this.toast.success('Access revoked.');
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'The access could not be revoked.'),
    });
  }

  private formatDate(value: string): string {
    return new Date(value).toLocaleDateString('en-IN', { day: 'numeric', month: 'short', year: 'numeric' });
  }
}
