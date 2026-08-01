import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { DxButtonModule } from 'devextreme-angular';

import { AssetsApi } from '../../core/api/api.contracts';
import type { AssetListItem } from '../../core/api/models';
import { Capabilities } from '../../core/auth/capabilities';
import { SessionService } from '../../core/auth/session.service';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { AmsGridColumn, EntityGrid } from '../../shared/ui/entity-grid';
import { PageHeader } from '../../shared/ui/page-header';
import { SegmentedFilter } from '../../shared/ui/segmented-filter';

import { AssetDetailDrawer } from './asset-detail-drawer';
import { AssetFormDialog } from './asset-form-dialog';

const COLUMNS: readonly AmsGridColumn[] = [
  { dataField: 'assetNumber', caption: 'Asset #', width: 105, kind: 'mono' },
  { dataField: 'assetName', caption: 'Name', minWidth: 190, kind: 'strong' },
  // 132 rather than 105: the header style uppercases and letter-spaces,
  // so "CATEGORY" is wider than the values under it and was ellipsing to
  // "CATEGO…" — a column heading nobody can read is a column nobody sorts.
  { dataField: 'categoryName', caption: 'Category', width: 132 },
  { dataField: 'locationName', caption: 'Location', minWidth: 120 },
  { dataField: 'holderName', caption: 'Holder', minWidth: 130 },
  // Serial lives in the drawer, not here: the design's register is six columns
  // wide, and a seventh pushes the status — the column people scan for — off
  // the right edge on a laptop.
  { dataField: 'statusName', caption: 'Status', width: 130, kind: 'status' },
];

/**
 * The register.
 *
 * The status filter and the search term go to the server rather than filtering a
 * page already in the browser. On seed data the difference is invisible; on a
 * real registry, filtering client-side means "Allocated" shows the allocated
 * rows *of the first fifty*, which is a wrong answer that looks like a right one.
 *
 * The search term is read from `?q=`, so the shell's global search lands here
 * without the two of them sharing a service — and so a filtered view can be
 * pasted to a colleague and open the same way.
 */
@Component({
  selector: 'ams-asset-list-page',
  imports: [
    AssetDetailDrawer,
    AssetFormDialog,
    DxButtonModule,
    EntityGrid,
    PageHeader,
    SegmentedFilter,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="layout">
      <div class="main">
        <ams-page-header title="Assets" [count]="countLabel()">
          <ams-segmented-filter [options]="statuses" [(value)]="status" />

          @if (canCreate()) {
            <dx-button
              type="default"
              stylingMode="contained"
              icon="plus"
              text="New asset"
              (onClick)="formOpen.set(true)"
            />
          }
        </ams-page-header>

        <ams-entity-grid
          [data]="rows()"
          [columns]="columns"
          [allowExport]="true"
          exportName="ams-assets"
          height="calc(100vh - 12rem)"
          noDataText="No assets match this filter."
          (rowActivated)="select($event)"
        />
      </div>

      @if (selectedId(); as id) {
        <ams-asset-detail-drawer
          [assetId]="id"
          (closed)="selectedId.set(null)"
          (changed)="page.reload()"
        />
      }
    </div>

    <ams-asset-form-dialog [(visible)]="formOpen" (created)="page.reload()" />
  `,
  styles: `
    .layout {
      display: flex;
      gap: 0;
      align-items: stretch;
      margin: -1.5rem -1.75rem -4.375rem;
      min-height: calc(100vh - 3.625rem);
    }

    .main {
      flex: 1;
      min-width: 0;
      padding: 1.5rem 1.75rem 4.375rem;
    }
  `,
})
export class AssetListPage {
  private readonly assets = inject(AssetsApi);
  private readonly route = inject(ActivatedRoute);
  private readonly refresh = inject(RefreshBus);
  private readonly session = inject(SessionService);

  protected readonly columns = COLUMNS;

  protected readonly statuses = ['All', 'In Stock', 'Allocated', 'Under Repair', 'Scrapped'];

  protected readonly status = signal('All');

  protected readonly formOpen = signal(false);

  protected readonly selectedId = signal<number | null>(null);

  private readonly queryParams = toSignal(this.route.queryParamMap, { initialValue: null });

  protected readonly search = computed(() => this.queryParams()?.get('q') ?? '');

  protected readonly page = rxResource({
    params: () => ({
      status: this.status() === 'All' ? undefined : this.status(),
      search: this.search() || undefined,
      version: this.refresh.version(),
    }),
    stream: ({ params }) =>
      this.assets.list({ status: params.status, search: params.search, take: 500 }),
  });

  protected readonly rows = computed<readonly AssetListItem[]>(() => this.page.value()?.items ?? []);

  protected readonly countLabel = computed(() => {
    const total = this.page.value()?.totalCount;
    return total === undefined ? null : `${total}`;
  });

  protected readonly canCreate = computed(() => this.session.has(Capabilities.assetEdit));

  protected select(asset: AssetListItem): void {
    this.selectedId.set(asset.id);
  }
}
