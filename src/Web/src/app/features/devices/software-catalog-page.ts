import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Observable } from 'rxjs';
import {
  DxButtonModule,
  DxCheckBoxModule,
  DxNumberBoxModule,
  DxPopupModule,
  DxTextBoxModule,
} from 'devextreme-angular';
import { DxTemplateModule } from 'devextreme-angular/core';

import { DevicesApi, SoftwareCatalogApi } from '../../core/api/api.contracts';
import type { IssuedKeyResponse, SoftwareCatalogRow } from '../../core/api/models';
import { Capabilities } from '../../core/auth/capabilities';
import { SessionService } from '../../core/auth/session.service';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';
import { ConfirmDialog } from '../../shared/ui/confirm-dialog';
import { AmsGridColumn, EntityGrid } from '../../shared/ui/entity-grid';
import { PageHeader } from '../../shared/ui/page-header';

const COLUMNS: readonly AmsGridColumn[] = [
  { dataField: 'softwareName', caption: 'Title', minWidth: 200, kind: 'strong' },
  { dataField: 'publisher', caption: 'Publisher', minWidth: 150, kind: 'muted' },
  { dataField: 'licensedSeats', caption: 'Licensed', width: 100, alignment: 'right', kind: 'number' },
  { dataField: 'installedCount', caption: 'Installed', width: 100, alignment: 'right', kind: 'number' },
  { dataField: 'remainingLabel', caption: 'Remaining', width: 110, alignment: 'right' },
  { dataField: 'stateLabel', caption: 'State', width: 120, kind: 'status' },
];

/** A catalogue row with the derived text the grid renders. */
interface CatalogRow extends SoftwareCatalogRow {
  readonly remainingLabel: string;
  readonly stateLabel: string;
}

/**
 * The licence register, and the agent keys that feed it.
 *
 * Two things on one screen because they are two halves of the same question:
 * the catalogue says what was bought, the agents report what is installed, and
 * the compliance report is the difference. Splitting them across two routes
 * would mean opening both to understand either.
 *
 * Seats remaining is shown as a signed number, not clamped at zero. A negative
 * is the finding — it is exactly how many licences somebody has to buy — and
 * hiding it behind "0" turns a purchase order into a surprise at audit.
 */
@Component({
  selector: 'ams-software-catalog-page',
  imports: [
    ConfirmDialog,
    DxButtonModule,
    DxCheckBoxModule,
    DxNumberBoxModule,
    DxPopupModule,
    DxTemplateModule,
    DxTextBoxModule,
    EntityGrid,
    PageHeader,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './software-catalog-page.html',
  styleUrl: './software-catalog-page.scss',
})
export class SoftwareCatalogPage {
  private readonly catalog = inject(SoftwareCatalogApi);
  private readonly devices = inject(DevicesApi);
  private readonly session = inject(SessionService);
  private readonly refresh = inject(RefreshBus);
  private readonly toast = inject(ToastService);

  protected readonly columns = COLUMNS;

  protected readonly includeInactive = signal(false);

  private readonly catalogResource = rxResource({
    params: () => ({ includeInactive: this.includeInactive(), version: this.refresh.version() }),
    stream: ({ params }) => this.catalog.list(params.includeInactive),
  });

  protected readonly canManage = computed(() => this.session.has(Capabilities.deviceManage));

  protected readonly rows = computed<readonly CatalogRow[]>(() =>
    (this.catalogResource.value() ?? []).map((row) => ({
      ...row,
      remainingLabel: remainingLabel(row),
      stateLabel: row.isBlacklisted ? 'Blacklisted' : row.isActive ? 'Active' : 'Retired',
    })),
  );

  /* -------------------------------------------------------- catalogue form */

  protected readonly formOpen = signal(false);
  protected readonly editing = signal<SoftwareCatalogRow | null>(null);
  protected readonly busy = signal(false);
  protected readonly name = signal('');
  protected readonly publisher = signal('');
  protected readonly seats = signal<number | null>(null);
  protected readonly blacklisted = signal(false);

  protected readonly canSave = computed(() => this.name().trim().length > 0);

  protected openAdd(): void {
    this.editing.set(null);
    this.name.set('');
    this.publisher.set('');
    this.seats.set(null);
    this.blacklisted.set(false);
    this.formOpen.set(true);
  }

  protected openEdit(row: SoftwareCatalogRow): void {
    this.editing.set(row);
    this.name.set(row.softwareName);
    this.publisher.set(row.publisher ?? '');
    this.seats.set(row.licensedSeats);
    this.blacklisted.set(row.isBlacklisted);
    this.formOpen.set(true);
  }

  protected save(): void {
    if (!this.canSave()) {
      return;
    }

    const target = this.editing();

    const request = {
      softwareName: this.name().trim(),
      publisher: this.publisher().trim() || null,
      licensedSeats: this.seats(),
      contractId: target?.contractId ?? null,
      isBlacklisted: this.blacklisted(),
      isActive: target?.isActive ?? true,
    };

    this.busy.set(true);

    // Typed as one observable of the wider result: create returns the new row,
    // update returns nothing, and this path only cares that it finished.
    const call: Observable<unknown> =
      target === null ? this.catalog.create(request) : this.catalog.update(target.id, request);

    call.subscribe({
      next: () => {
        this.busy.set(false);
        this.formOpen.set(false);
        this.toast.success(target === null ? 'Title catalogued.' : 'Catalogue entry updated.');
        this.refresh.bump();
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.toast.failure(error, 'The catalogue entry could not be saved.');
      },
    });
  }

  /* ------------------------------------------------------------- retiring */

  protected readonly retireOpen = signal(false);
  protected readonly retireTarget = signal<SoftwareCatalogRow | null>(null);

  protected openRetire(row: SoftwareCatalogRow): void {
    this.retireTarget.set(row);
    this.retireOpen.set(true);
  }

  protected readonly retireMessage = computed(() => {
    const target = this.retireTarget();

    return target === null
      ? ''
      : `${target.softwareName} stops appearing on new compliance runs. It is deactivated rather than deleted, because a licence held last year is part of the answer to "were we compliant then".`;
  });

  protected retire(): void {
    const target = this.retireTarget();

    if (target === null) {
      return;
    }

    this.catalog.deactivate(target.id).subscribe({
      next: () => {
        this.toast.success(`${target.softwareName} retired.`);
        this.retireTarget.set(null);
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'The entry could not be retired.'),
    });
  }

  /* ----------------------------------------------------------- agent keys */

  protected readonly keyOpen = signal(false);
  protected readonly keyName = signal('');

  /** The plaintext key, shown once. The server stores only its hash. */
  protected readonly issuedKey = signal<IssuedKeyResponse | null>(null);

  protected openIssueKey(): void {
    this.keyName.set('');
    this.issuedKey.set(null);
    this.keyOpen.set(true);
  }

  protected issueKey(): void {
    const name = this.keyName().trim();

    if (!name) {
      return;
    }

    this.busy.set(true);

    this.devices.issueKey(name).subscribe({
      next: (issued) => {
        this.busy.set(false);
        // Held on screen rather than toasted: a toast disappears, and this is
        // the only time this value is ever readable.
        this.issuedKey.set(issued);
        this.toast.success('Key issued. Copy it now — it is not shown again.');
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.toast.failure(error, 'The key could not be issued.');
      },
    });
  }
}

/**
 * Seats left, or why the question does not apply.
 *
 * An uncatalogued title has no licence count, which is different from having
 * none left — the first is a gap in the register, the second is a purchase to
 * make.
 */
function remainingLabel(row: SoftwareCatalogRow): string {
  if (row.licensedSeats === null) {
    return 'Not licensed';
  }

  return `${row.licensedSeats - row.installedCount}`;
}
