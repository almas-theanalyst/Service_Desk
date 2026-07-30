import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { DxButtonModule } from 'devextreme-angular';

import { AllocationsApi, AssetsApi } from '../../core/api/api.contracts';
import { Capabilities } from '../../core/auth/capabilities';
import { SessionService } from '../../core/auth/session.service';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';
import { AllocateDialog } from '../allocations/allocate-dialog';
import { ConfirmDialog } from '../../shared/ui/confirm-dialog';
import { EventTimeline } from '../../shared/ui/event-timeline';
import { StatusChip } from '../../shared/ui/status-chip';

/**
 * Everything known about one asset, beside the list rather than instead of it.
 *
 * A drawer rather than a detail route: the register is how people work — scan a
 * row, open it, act, move to the next — and a full-page navigation loses the
 * scroll position and the filter that got them there.
 *
 * Which actions appear is decided from the asset's state *and* the caller's
 * capabilities, not from either alone. Offering "Allocate" on an allocated asset
 * is an invitation to a 409; offering it to somebody who cannot approve is an
 * invitation to a 403.
 */
@Component({
  selector: 'ams-asset-detail-drawer',
  imports: [
    AllocateDialog,
    ConfirmDialog,
    CurrencyPipe,
    DxButtonModule,
    EventTimeline,
    StatusChip,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (detail.value(); as asset) {
      <header class="head">
        <div class="head__ring"></div>
        <div class="head__body">
          <div>
            <div class="head__number ams-mono">{{ asset.assetNumber }}</div>
            <div class="head__name ams-display">{{ asset.assetName }}</div>
            <span class="head__status">{{ asset.statusName }}</span>
          </div>

          <dx-button
            icon="close"
            stylingMode="text"
            hint="Close"
            [elementAttr]="{ 'aria-label': 'Close asset detail' }"
            (onClick)="closed.emit()"
          />
        </div>
      </header>

      <dl class="specs">
        <div class="spec"><dt>Category</dt><dd>{{ asset.categoryName }}</dd></div>
        <div class="spec"><dt>Serial</dt><dd class="ams-mono">{{ asset.serialNumber ?? '—' }}</dd></div>
        <div class="spec"><dt>Location</dt><dd>{{ asset.locationName ?? '—' }}</dd></div>
        <div class="spec"><dt>Holder</dt><dd>{{ asset.holderName ?? '—' }}</dd></div>
        <div class="spec">
          <dt>Cost</dt>
          <dd class="ams-mono">{{ asset.purchaseCost | currency: 'INR' : 'symbol-narrow' : '1.0-0' }}</dd>
        </div>
        <div class="spec"><dt>QR value</dt><dd class="ams-mono">{{ asset.qrCodeValue }}</dd></div>
        <div class="spec">
          <dt>Verification</dt>
          <dd>
            @if (asset.verificationCondition) {
              <ams-status-chip [status]="asset.verificationCondition" />
              <span class="by">by {{ asset.verifiedBy }}</span>
            } @else {
              <span class="pending">Pending this cycle</span>
            }
          </dd>
        </div>
      </dl>

      <!-- Hidden entirely when nothing is offered: an empty bordered strip reads
           as a row of controls that failed to load. -->
      @if (canAllocate() || returnableAllocationId() || canScrap()) {
        <div class="actions">
          @if (canAllocate()) {
            <dx-button
              type="default"
              stylingMode="contained"
              text="Allocate"
              (onClick)="allocateOpen.set(true)"
            />
          }
          @if (returnableAllocationId(); as allocationId) {
            <dx-button
              stylingMode="outlined"
              text="Receive return"
              (onClick)="receive(allocationId)"
            />
          }
          @if (canScrap()) {
            <dx-button stylingMode="text" text="Scrap" (onClick)="scrapOpen.set(true)" />
          }
        </div>
      }

      <section class="timeline">
        <h3 class="timeline__title">Event timeline</h3>
        <ams-event-timeline [events]="events.value() ?? []" />
      </section>

      <ams-allocate-dialog
        [(visible)]="allocateOpen"
        [assetId]="asset.id"
        [assetNumber]="asset.assetNumber"
        [assetName]="asset.assetName"
        (submitted)="reload()"
      />

      <ams-confirm-dialog
        [(visible)]="scrapOpen"
        title="Scrap this asset?"
        [message]="scrapMessage()"
        confirmLabel="Scrap asset"
        (confirmed)="scrap(asset.id)"
      />
    }
  `,
  styleUrl: './asset-detail-drawer.scss',
})
export class AssetDetailDrawer {
  private readonly assets = inject(AssetsApi);
  private readonly allocations = inject(AllocationsApi);
  private readonly session = inject(SessionService);
  private readonly refresh = inject(RefreshBus);
  private readonly toast = inject(ToastService);

  readonly assetId = input.required<number>();

  readonly closed = output<void>();

  readonly changed = output<void>();

  protected readonly allocateOpen = signal(false);
  protected readonly scrapOpen = signal(false);

  protected readonly detail = rxResource({
    params: () => ({ id: this.assetId(), version: this.refresh.version() }),
    stream: ({ params }) => this.assets.get(params.id),
  });

  protected readonly events = rxResource({
    params: () => ({ id: this.assetId(), version: this.refresh.version() }),
    stream: ({ params }) => this.assets.events(params.id),
  });

  private readonly openAllocations = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.allocations.list(),
  });

  protected readonly canAllocate = computed(
    () =>
      this.detail.value()?.statusName === 'In Stock' &&
      this.session.has(Capabilities.allocationApprove),
  );

  protected readonly canScrap = computed(() => {
    const status = this.detail.value()?.statusName;
    return status !== undefined && status !== 'Scrapped' && status !== 'Allocated' &&
      this.session.has(Capabilities.assetScrap);
  });

  /** The allocation this asset's holder has asked to hand back, if any. */
  protected readonly returnableAllocationId = computed(() => {
    if (!this.session.has(Capabilities.allocationApprove)) {
      return null;
    }

    const id = this.assetId();

    return (
      this.openAllocations
        .value()
        ?.find(
          (allocation) => allocation.assetId === id && allocation.status === 'ReturnRequested',
        )?.id ?? null
    );
  });

  protected readonly scrapMessage = computed(
    () =>
      `${this.detail.value()?.assetNumber ?? 'This asset'} will be marked scrapped and drop out of every active register. ` +
      'The record and its timeline stay, but it cannot be allocated again.',
  );

  protected reload(): void {
    this.detail.reload();
    this.events.reload();
    this.changed.emit();
  }

  protected receive(allocationId: number): void {
    this.allocations.receiveReturn(allocationId).subscribe({
      next: () => {
        this.toast.success('Return received — asset back in stock');
        this.refresh.bump();
        this.reload();
      },
      error: (error: unknown) => this.toast.failure(error, 'The return could not be received.'),
    });
  }

  protected scrap(assetId: number): void {
    this.assets.scrap(assetId).subscribe({
      next: () => {
        this.toast.success('Asset scrapped');
        this.refresh.bump();
        this.reload();
      },
      error: (error: unknown) => this.toast.failure(error, 'The asset could not be scrapped.'),
    });
  }
}
