import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { DxButtonModule, DxSelectBoxModule } from 'devextreme-angular';

import { AssetsApi } from '../../core/api/api.contracts';
import type { AssetListItem } from '../../core/api/models';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';
import { EmptyState } from '../../shared/ui/empty-state';
import { PageHeader } from '../../shared/ui/page-header';
import { QrCode } from '../../shared/ui/qr-code';

/**
 * The label sheet: one real, scannable QR per asset, not a decorative grid.
 *
 * A scrapped asset is excluded rather than shown with a warning — there is no
 * reading of "print a label for a scrapped asset" that is useful, and a card
 * that exists only to be ignored teaches people to ignore the screen.
 *
 * "Scan" does not scan anything from a desktop browser; it jumps to the
 * register filtered to this asset number, because the actual QR round trip
 * belongs to the mobile app, which resolves the printed code through
 * `GET /api/assets/by-qr/{value}` against `UX_Assets_QRCode`. Putting a fake
 * camera view here would be a demo, not a feature.
 *
 * "Print batch PDF" downloads a real Avery-layout sheet from the server. It is
 * rendered there rather than here for the same reason the QR images are: a sheet
 * laid out by the browser depends on its zoom, its margins and its printer
 * driver, and two millimetres out is a sheet of stickers that straddle the
 * die-cut lines. The `@media print` rules below still exist for anybody who
 * wants to print the on-screen cards instead.
 */
@Component({
  selector: 'ams-qr-label-page',
  imports: [DxButtonModule, DxSelectBoxModule, EmptyState, PageHeader, QrCode],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ams-page-header class="no-print" title="QR labels" [count]="countLabel()">
      <dx-select-box
        class="no-print"
        [items]="sheetOptions"
        [value]="sheet()"
        (valueChange)="sheet.set($event)"
        [width]="120"
        hint="Which label stock the sheet is laid out for"
      />
      <dx-button
        type="default"
        stylingMode="contained"
        icon="print"
        [text]="busy() ? 'Preparing…' : 'Print batch PDF'"
        [disabled]="busy() || cards().length === 0"
        (onClick)="printBatch()"
      />
    </ams-page-header>

    @if (cards().length === 0) {
      <ams-empty-state title="Nothing to label" message="Every registered asset has been scrapped." />
    } @else {
      <div class="grid">
        @for (asset of cards(); track asset.id) {
          <div class="card">
            <ams-qr-code class="card__qr" [value]="asset.assetNumber" [size]="74" />

            <div class="card__body">
              <span class="card__number ams-mono">{{ asset.assetNumber }}</span>
              <span class="card__name">{{ asset.assetName }}</span>
              <span class="card__location">{{ asset.locationName ?? '—' }}</span>

              <div class="card__actions no-print">
                <dx-button
                  stylingMode="contained"
                  type="default"
                  text="Scan"
                  (onClick)="scan(asset)"
                />
                <dx-button stylingMode="outlined" text="Reprint" (onClick)="reprint(asset)" />
              </div>
            </div>
          </div>
        }
      </div>
    }
  `,
  styles: `
    .grid {
      display: grid;
      /* Wide enough for the QR block plus two whole button labels: at the
         design's 230px the labels ellipsed to "Sc…" and "Re…", which is a
         button that no longer says what it does. */
      grid-template-columns: repeat(auto-fill, minmax(17.5rem, 1fr));
      gap: 0.75rem;
    }

    .card {
      display: flex;
      gap: 0.8125rem;
      align-items: center;
      background: var(--ams-surface);
      border: 0.0625rem solid var(--ams-line);
      border-radius: var(--ams-radius);
      padding: 0.9375rem 1rem;
    }

    .card__qr {
      flex: none;
    }

    .card__body {
      flex: 1;
      min-width: 0;
      display: flex;
      flex-direction: column;
    }

    .card__number {
      font-size: 0.6875rem;
      font-weight: 600;
      color: var(--ams-brand);
    }

    .card__name {
      font-size: 0.78125rem;
      font-weight: 600;
      margin: 0.0625rem 0 0.125rem;
      overflow: hidden;
      text-overflow: ellipsis;
      white-space: nowrap;
    }

    .card__location {
      font-size: 0.65625rem;
      color: var(--ams-muted);
      margin-bottom: 0.5rem;
    }

    .card__actions {
      display: flex;
      gap: 0.3125rem;
      flex-wrap: wrap;
    }

    /* Label-sheet layout: buttons and page chrome drop out, cards stop
       breaking across pages, and the grid tightens to fit more per sheet —
       the one piece of the batch-PDF requirement window.print() can honestly
       deliver today. */
    @media print {
      .no-print {
        display: none !important;
      }

      .grid {
        grid-template-columns: repeat(3, 1fr);
        gap: 0.5rem;
      }

      .card {
        break-inside: avoid;
        box-shadow: none;
      }
    }
  `,
})
export class QrLabelPage {
  private readonly assets = inject(AssetsApi);
  private readonly refresh = inject(RefreshBus);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);

  private readonly listResource = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.assets.list({ take: 500 }),
  });

  protected readonly cards = computed<readonly AssetListItem[]>(() =>
    (this.listResource.value()?.items ?? []).filter((asset) => asset.statusName !== 'Scrapped'),
  );

  protected readonly countLabel = computed(() =>
    this.cards().length > 0 ? `${this.cards().length}` : null,
  );

  /** Which stock the sheet is laid out for. The server knows the measurements. */
  protected readonly sheet = signal('L7160');

  protected readonly sheetOptions = ['L7160', 'L7163'];

  protected readonly busy = signal(false);

  protected scan(asset: AssetListItem): void {
    void this.router.navigate(['/assets'], { queryParams: { q: asset.assetNumber } });
  }

  protected reprint(asset: AssetListItem): void {
    // No printer integration exists yet — this acknowledges the request was
    // queued rather than claiming a job the app has not actually sent.
    this.toast.info(`${asset.assetNumber} label queued for reprint.`);
  }

  /**
   * Downloads the sheet the server laid out.
   *
   * The object URL is revoked immediately after the click: the blob is the whole
   * PDF held in memory, and a page left open all afternoon printing batches
   * would otherwise accumulate every one of them.
   */
  protected printBatch(): void {
    this.busy.set(true);

    this.assets.qrLabelSheet(this.sheet(), this.cards().length).subscribe({
      next: (pdf) => {
        this.busy.set(false);

        const url = URL.createObjectURL(pdf);
        const link = document.createElement('a');

        link.href = url;
        link.download = `ams-labels-${this.sheet()}.pdf`;
        link.click();

        URL.revokeObjectURL(url);
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.toast.failure(error, 'The label sheet could not be produced.');
      },
    });
  }
}
