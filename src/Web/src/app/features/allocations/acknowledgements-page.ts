import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { DxButtonModule } from 'devextreme-angular';

import { AcknowledgementsApi, AssetsApi } from '../../core/api/api.contracts';
import type { AcknowledgementRow, SiteRow } from '../../core/api/models';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';
import { AmsGridColumn, EntityGrid } from '../../shared/ui/entity-grid';
import { PageHeader } from '../../shared/ui/page-header';

const COLUMNS: readonly AmsGridColumn[] = [
  { dataField: 'assetLabel', caption: 'Allocation', kind: 'strong' },
  { dataField: 'employeeName', caption: 'Employee', width: 190 },
  { dataField: 'status', caption: 'Status', width: 200, kind: 'status' },
];

/** What each step of the consent state machine offers next. `Completed` offers nothing. */
/**
 * What to offer next, per status.
 *
 * Keyed by the status string the server sends. Each label maps to its own
 * endpoint — there is no single "advance" call, because deciding what comes
 * next is the server's rule and a client that guessed would be a second copy
 * of the state machine.
 */
const NEXT_STEP_LABEL: Readonly<Record<string, string | null>> = {
  NotGenerated: 'Generate consent PDF',
  PendingSignature: 'Capture signature',
  PendingManagerApproval: 'Manager approve',
  Completed: null,
};

/**
 * The consent trail every allocation needs, and where it hands off to a site.
 *
 * `AcknowledgementStatus` is a straight line — NotGenerated → PendingSignature
 * → PendingManagerApproval → Completed — and `advance()` is the one call that
 * moves a row along it. The client never decides what state comes next; the
 * server does, which is why the button's label is read out of a lookup keyed
 * by the *current* status rather than computed from what the client thinks
 * should happen.
 *
 * The site cards below are a separate concern sharing the page because mapping
 * an asset to a customer site is the other half of "who has this and where is
 * it" — the acknowledgement says an employee has it, the mapping says which
 * site it physically sits at. "Map asset here" is disabled with nothing to map
 * rather than silently sending an invalid id: `UX_SiteMapping_OneActivePerAsset`
 * would reject a duplicate anyway, but an id of zero is not a duplicate, it is
 * garbage, and garbage should never leave the browser.
 */
@Component({
  selector: 'ams-acknowledgements-page',
  imports: [DxButtonModule, EntityGrid, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './acknowledgements-page.html',
  styleUrl: './acknowledgements-page.scss',
})
export class AcknowledgementsPage {
  private readonly acknowledgements = inject(AcknowledgementsApi);
  private readonly assets = inject(AssetsApi);
  private readonly refresh = inject(RefreshBus);
  private readonly toast = inject(ToastService);

  protected readonly columns = COLUMNS;

  private readonly ackResource = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.acknowledgements.list(),
  });

  private readonly siteResource = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.acknowledgements.sites(),
  });

  /** In-stock only — an asset already with someone is not free to map anywhere. */
  private readonly inStockAssets = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.assets.list({ status: 'In Stock', take: 200 }),
  });

  protected readonly rows = computed<readonly AcknowledgementRow[]>(
    () => this.ackResource.value() ?? [],
  );

  protected readonly sites = computed<readonly SiteRow[]>(() => this.siteResource.value() ?? []);

  protected readonly countLabel = computed(() => `${this.rows().length}`);

  /** The one asset "Map asset here" offers. `null` disables every card's button. */
  protected readonly mappableAssetId = computed(() => this.inStockAssets.value()?.items[0]?.id ?? null);

  protected actionLabel(status: string): string | null {
    return NEXT_STEP_LABEL[status] ?? null;
  }

  /**
   * Takes the step the row's status calls for.
   *
   * Signing sends an empty path: capturing the image is the mobile app's job,
   * and this screen records that a signature was taken rather than pretending
   * to draw one.
   */
  protected advance(row: AcknowledgementRow): void {
    const step =
      row.status === 'NotGenerated'
        ? this.acknowledgements.generate(row.allocationId)
        : row.status === 'PendingSignature'
          ? this.acknowledgements.sign(row.allocationId, '')
          : this.acknowledgements.approve(row.allocationId);

    step.subscribe({
      next: () => {
        this.toast.success('Moved to the next step.');
        this.refresh.bump();
      },
      error: (error: unknown) => {
        this.toast.failure(error, 'The acknowledgement could not be advanced.');
      },
    });
  }

  protected mapAsset(site: SiteRow): void {
    const assetId = this.mappableAssetId();

    if (assetId === null) {
      return;
    }

    this.acknowledgements.mapAsset(site.id, assetId).subscribe({
      next: () => {
        this.toast.success(`Mapped to ${site.siteName}.`);
        this.refresh.bump();
      },
      error: (error: unknown) => {
        this.toast.failure(error, 'The asset could not be mapped to this site.');
      },
    });
  }
}
