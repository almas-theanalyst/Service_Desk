import { ChangeDetectionStrategy, Component, computed, inject, model, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import {
  DxButtonModule,
  DxPopupModule,
  DxSelectBoxModule,
  DxTextBoxModule,
} from 'devextreme-angular';
import { DxTemplateModule } from 'devextreme-angular/core';

import { AssetsApi, MovementsApi, OrganizationApi } from '../../core/api/api.contracts';
import { MovementType } from '../../core/api/models';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';

/** Mutable: DevExtreme types every `items` input as `any[]`. */
const TYPE_OPTIONS: { text: string; value: MovementType }[] = [
  { text: 'Transfer to another branch', value: MovementType.Transfer },
  { text: 'Handover to head office', value: MovementType.HandoverToHO },
];

/**
 * Despatching an asset.
 *
 * The movements register could only ever *receive* a shipment — nothing in the
 * web app could create one, so every movement had to originate elsewhere and
 * the receive screen listed rows nobody here could have sent.
 *
 * Courier, tracking and challan numbers are optional because a movement between
 * two floors of the same building has none of them, and requiring a tracking
 * number for a walk across a corridor is how people learn to type "n/a".
 */
@Component({
  selector: 'ams-movement-form-dialog',
  imports: [
    DxButtonModule,
    DxPopupModule,
    DxSelectBoxModule,
    DxTemplateModule,
    DxTextBoxModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <dx-popup
      [visible]="visible()"
      (visibleChange)="visible.set($event)"
      title="New movement"
      [width]="440"
      [height]="'auto'"
      [showCloseButton]="true"
      [hideOnOutsideClick]="true"
    >
      <div *dxTemplate="let data of 'content'" class="form">
        <label class="field">
          <span class="field__label">Asset</span>
          <dx-select-box
            [items]="assetItems()"
            displayExpr="assetNumber"
            valueExpr="id"
            [value]="assetId()"
            (valueChange)="assetId.set($event)"
            [searchEnabled]="true"
            placeholder="Choose an asset"
          />
        </label>

        <label class="field">
          <span class="field__label">Kind</span>
          <dx-select-box
            [items]="typeOptions"
            displayExpr="text"
            valueExpr="value"
            [value]="movementType()"
            (valueChange)="movementType.set($event)"
          />
        </label>

        <label class="field">
          <span class="field__label">Destination</span>
          <dx-select-box
            [items]="locationItems()"
            displayExpr="locationName"
            valueExpr="id"
            [value]="toLocationId()"
            (valueChange)="toLocationId.set($event)"
            placeholder="Choose a branch"
          />
        </label>

        <div class="row">
          <label class="field">
            <span class="field__label">Courier</span>
            <dx-text-box
              [value]="courierName()"
              (valueChange)="courierName.set($event)"
              valueChangeEvent="input"
              placeholder="Optional"
            />
          </label>

          <label class="field">
            <span class="field__label">Tracking number</span>
            <dx-text-box
              [value]="trackingNumber()"
              (valueChange)="trackingNumber.set($event)"
              valueChangeEvent="input"
              placeholder="Optional"
            />
          </label>
        </div>

        <label class="field">
          <span class="field__label">Challan number</span>
          <dx-text-box
            [value]="challanNumber()"
            (valueChange)="challanNumber.set($event)"
            valueChangeEvent="input"
            placeholder="Optional"
          />
        </label>

        @if (error(); as message) {
          <p class="error">{{ message }}</p>
        }

        <div class="actions">
          <dx-button stylingMode="outlined" text="Cancel" (onClick)="visible.set(false)" />
          <dx-button
            type="default"
            stylingMode="contained"
            text="Despatch"
            [disabled]="!canSubmit() || busy()"
            (onClick)="submit()"
          />
        </div>
      </div>
    </dx-popup>
  `,
  styles: `
    .form {
      display: grid;
      gap: 0.875rem;
    }

    .row {
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 0.75rem;
    }

    .field {
      display: grid;
      gap: 0.3rem;
    }

    .field__label {
      font-size: 0.8rem;
      color: var(--ams-text-muted);
    }

    .error {
      margin: 0;
      color: var(--ams-danger);
      font-size: 0.8rem;
    }

    .actions {
      display: flex;
      justify-content: flex-end;
      gap: 0.5rem;
    }
  `,
})
export class MovementFormDialog {
  private readonly movements = inject(MovementsApi);
  private readonly assets = inject(AssetsApi);
  private readonly organization = inject(OrganizationApi);
  private readonly refresh = inject(RefreshBus);
  private readonly toast = inject(ToastService);

  readonly visible = model(false);

  readonly despatched = output<void>();

  protected readonly typeOptions = TYPE_OPTIONS;

  protected readonly assetId = signal<number | null>(null);
  protected readonly toLocationId = signal<number | null>(null);
  protected readonly movementType = signal<MovementType>(MovementType.Transfer);
  protected readonly courierName = signal('');
  protected readonly trackingNumber = signal('');
  protected readonly challanNumber = signal('');
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  private readonly assetsResource = rxResource({
    // In-stock only: despatching an asset somebody is holding would have it in
    // two places, and the server refuses it anyway.
    stream: () => this.assets.list({ status: 'In Stock', take: 200 }),
  });

  private readonly locationsResource = rxResource({
    stream: () => this.organization.locations(),
  });

  protected readonly assetItems = computed(() => [...(this.assetsResource.value()?.items ?? [])]);

  protected readonly locationItems = computed(() => [...(this.locationsResource.value() ?? [])]);

  protected readonly canSubmit = computed(
    () => this.assetId() !== null && this.toLocationId() !== null,
  );

  protected submit(): void {
    const assetId = this.assetId();
    const toLocationId = this.toLocationId();

    if (assetId === null || toLocationId === null) {
      return;
    }

    this.busy.set(true);
    this.error.set(null);

    this.movements
      .create({
        assetId,
        toLocationId,
        movementType: this.movementType(),
        courierName: this.courierName().trim() || null,
        trackingNumber: this.trackingNumber().trim() || null,
        challanNumber: this.challanNumber().trim() || null,
        remarks: null,
      })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.toast.success('Despatched. It appears at the destination once received.');
          this.reset();
          this.visible.set(false);
          this.refresh.bump();
          this.despatched.emit();
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.error.set(
            error instanceof Error && error.message
              ? error.message
              : 'The movement could not be created.',
          );
        },
      });
  }

  private reset(): void {
    this.assetId.set(null);
    this.toLocationId.set(null);
    this.courierName.set('');
    this.trackingNumber.set('');
    this.challanNumber.set('');
  }
}
