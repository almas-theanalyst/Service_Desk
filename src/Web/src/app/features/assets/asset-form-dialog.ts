import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  model,
  output,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import {
  DxButtonModule,
  DxCheckBoxModule,
  DxNumberBoxModule,
  DxPopupModule,
  DxSelectBoxModule,
  DxTextBoxModule,
} from 'devextreme-angular';
import { DxTemplateModule } from 'devextreme-angular/core';

import { AssetsApi, CustomFieldsApi, OrganizationApi } from '../../core/api/api.contracts';
import type { AssetDetail } from '../../core/api/models';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { failureMessage, ToastService } from '../../core/ui/toast.service';

/**
 * Registering an asset.
 *
 * The category selection drives a second set of fields read from
 * `CustomFieldDefinitions` — a laptop asks for battery health and a charger
 * serial, a server for its rack position. Those definitions are data an
 * administrator edits, so the form is built at runtime from them rather than
 * hard-coded per category, which is the whole reason the custom-field engine
 * exists.
 */
/** A 409 from the concurrency check, as HttpClient surfaces it. */
function isConflict(error: unknown): boolean {
  return typeof error === 'object' && error !== null && (error as { status?: number }).status === 409;
}

@Component({
  selector: 'ams-asset-form-dialog',
  imports: [
    DxButtonModule,
    DxCheckBoxModule,
    DxNumberBoxModule,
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
      [title]="editing() ? 'Edit asset' : 'New asset'"
      [width]="460"
      [height]="'auto'"
      [showCloseButton]="true"
      [hideOnOutsideClick]="true"
    >
      <div *dxTemplate="let data of 'content'" class="form">
        <label class="field">
          <span class="field__label">
            Asset number
            <span class="required">required</span>
          </span>
          <dx-text-box
            [value]="assetNumber()"
            (valueChange)="assetNumber.set($event)"
            valueChangeEvent="input"
            placeholder="e.g. LAP-2026-0184"
          />
        </label>

        <label class="field">
          <span class="field__label">
            Asset name
            <span class="required">required</span>
          </span>
          <dx-text-box
            [value]="assetName()"
            (valueChange)="assetName.set($event)"
            valueChangeEvent="input"
            placeholder="e.g. Dell Latitude 5440"
          />
        </label>

        <div class="row">
          <label class="field">
            <span class="field__label">Category</span>
            <dx-select-box
              [items]="categories()"
              displayExpr="categoryName"
              valueExpr="id"
              [value]="categoryId()"
              (valueChange)="categoryId.set($event)"
              placeholder="Choose a category"
            />
          </label>

          <label class="field">
            <span class="field__label">Location</span>
            <dx-select-box
              [items]="locationItems()"
              displayExpr="locationName"
              valueExpr="id"
              [value]="locationId()"
              (valueChange)="locationId.set($event)"
              [showDataBeforeSearch]="false"
            />
          </label>
        </div>

        <div class="row">
          <label class="field">
            <span class="field__label">Serial number</span>
            <dx-text-box
              [value]="serialNumber()"
              (valueChange)="serialNumber.set($event)"
              valueChangeEvent="input"
              placeholder="BIOS serial"
            />
          </label>

          <label class="field">
            <span class="field__label">Purchase cost</span>
            <dx-number-box
              [value]="$any(purchaseCost())"
              (valueChange)="purchaseCost.set($event)"
              format="₹ #,##0"
              [min]="0"
              [showClearButton]="true"
            />
          </label>
        </div>

        @if (customFields(); as fields) {
          @if (fields.length > 0) {
            <div class="custom">
              <span class="custom__title">{{ categoryLabel() }} details</span>

              @for (field of fields; track field.id) {
                <label class="field">
                  <span class="field__label">
                    {{ field.fieldName }}
                    @if (field.isRequired) {
                      <span class="required">required</span>
                    }
                  </span>

                  @switch (field.fieldType) {
                    @case ('Number') {
                      <dx-number-box [showClearButton]="true" />
                    }
                    @case ('Percentage') {
                      <dx-number-box format="#0'%'" [min]="0" [max]="100" [showSpinButtons]="true" />
                    }
                    @case ('Boolean') {
                      <dx-check-box [text]="field.fieldName" />
                    }
                    @default {
                      <dx-text-box valueChangeEvent="input" />
                    }
                  }
                </label>
              }
            </div>
          }
        }

        @if (error(); as message) {
          <p class="error" role="alert">{{ message }}</p>
        }

        <div class="actions">
          <dx-button stylingMode="outlined" text="Cancel" (onClick)="visible.set(false)" />
          <dx-button
            type="default"
            stylingMode="contained"
            [text]="busy() ? 'Creating…' : 'Create asset'"
            [disabled]="busy()"
            (onClick)="submit()"
          />
        </div>
      </div>
    </dx-popup>
  `,
  styles: `
    .form {
      display: flex;
      flex-direction: column;
      gap: 0.75rem;
    }

    .row {
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 0.625rem;
    }

    .field {
      display: flex;
      flex-direction: column;
      gap: 0.3125rem;
    }

    .field__label {
      font-size: 0.6875rem;
      font-weight: 600;
      color: var(--ams-ink-dim);
      display: flex;
      align-items: center;
      gap: 0.375rem;
    }

    .required {
      font-size: 0.5625rem;
      font-weight: 700;
      letter-spacing: 0.06em;
      text-transform: uppercase;
      color: var(--ams-brand);
    }

    .custom {
      display: flex;
      flex-direction: column;
      gap: 0.625rem;
      padding: 0.75rem;
      border: 0.0625rem dashed var(--ams-line);
      border-radius: var(--ams-radius-sm);
      background: var(--ams-surface-alt);
    }

    .custom__title {
      font-size: 0.625rem;
      font-weight: 700;
      letter-spacing: 0.07em;
      text-transform: uppercase;
      color: var(--ams-muted);
    }

    .error {
      margin: 0;
      font-size: 0.75rem;
      font-weight: 600;
      color: var(--ams-danger);
    }

    .actions {
      display: flex;
      justify-content: flex-end;
      gap: 0.5rem;
      margin-top: 0.25rem;
    }
  `,
})
export class AssetFormDialog {
  private readonly assets = inject(AssetsApi);
  private readonly organization = inject(OrganizationApi);
  private readonly fields = inject(CustomFieldsApi);
  private readonly refresh = inject(RefreshBus);
  private readonly toast = inject(ToastService);

  /**
   * The asset being corrected, or null to register a new one.
   *
   * One dialog for both because the fields are the same ones; a second
   * component would be the same form with a different verb, and the two would
   * drift the first time a field was added to one of them.
   */
  readonly asset = input<AssetDetail | null>(null);

  readonly visible = model(false);

  readonly created = output<void>();

  readonly saved = output<void>();

  private readonly categoriesResource = rxResource({
    stream: () => this.assets.categories(),
  });

  protected readonly categories = computed(() => [...(this.categoriesResource.value() ?? [])]);

  protected readonly editing = computed(() => this.asset() !== null);

  protected readonly assetNumber = signal('');
  protected readonly assetName = signal('');
  protected readonly categoryId = signal<number | null>(null);
  protected readonly locationId = signal<number | null>(null);
  protected readonly serialNumber = signal('');
  protected readonly purchaseCost = signal<number | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  private readonly locations = rxResource({
    stream: () => this.organization.locations(),
  });

  /** Mutable copy: DevExtreme types `items` as `any[]`, the clients return readonly. */
  protected readonly locationItems = computed(() => [...(this.locations.value() ?? [])]);

  /**
   * The definitions for the chosen category.
   *
   * The server returns every definition in one call, so the filtering happens
   * here rather than as a request per selection — the list is small, and a
   * round trip on every dropdown change makes the form feel like it is thinking.
   */
  private readonly allFields = rxResource({
    stream: () => this.fields.list(),
  });

  protected readonly customFields = computed(() =>
    (this.allFields.value() ?? []).filter((field) => field.assetCategoryId === this.categoryId()),
  );

  protected readonly categoryLabel = computed(
    () => this.categories().find((category) => category.id === this.categoryId())?.categoryName ?? 'Category',
  );

  /**
   * Loads the asset's current values into the form.
   *
   * Run from an effect rather than in the click handler so the fields are
   * already right when the dialog opens — a form that fills in after it is
   * visible reads as a flicker, and somebody who types fast can lose an edit
   * to it.
   */
  private readonly prefill = effect(() => {
    const asset = this.asset();

    if (asset === null) {
      return;
    }

    this.assetNumber.set(asset.assetNumber);
    this.assetName.set(asset.assetName);
    this.serialNumber.set(asset.serialNumber ?? '');
    this.purchaseCost.set(asset.purchaseCost);
  });

  protected readonly canSubmit = computed(
    () =>
      this.assetName().trim().length > 0 &&
      this.assetNumber().trim().length > 0 &&
      this.categoryId() !== null,
  );

  protected submit(): void {
    if (!this.assetName().trim()) {
      this.error.set('Asset name is required.');
      return;
    }

    const assetCategoryId = this.categoryId();

    if (assetCategoryId === null) {
      this.error.set('Pick a category.');
      return;
    }

    if (!this.assetNumber().trim()) {
      this.error.set('Asset number is required.');
      return;
    }

    this.busy.set(true);
    this.error.set(null);

    const editing = this.asset();

    if (editing !== null) {
      this.saveEdit(editing, assetCategoryId);

      return;
    }

    this.assets
      .create({
        assetNumber: this.assetNumber().trim(),
        assetName: this.assetName().trim(),
        assetCategoryId,
        currentLocationId: this.locationId(),
        serialNumber: this.serialNumber().trim() || null,
        acquisitionDate: null,
        make: null,
        model: null,
        processor: null,
        memoryGb: null,
        storageGb: null,
        operatingSystem: null,
        vendorId: null,
        purchaseOrderNumber: null,
        purchaseCost: this.purchaseCost(),
        warrantyStartDate: null,
        warrantyEndDate: null,
        remarks: null,
        customValues: null,
      })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.toast.success(`${this.assetName().trim()} registered`);
          this.reset();
          this.visible.set(false);
          this.refresh.bump();
          this.created.emit();
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.error.set(failureMessage(error, 'The asset could not be created.'));
        },
      });
  }

  /**
   * Saves a correction.
   *
   * The rowVersion the asset was read with goes back with it, so an edit made
   * against a stale copy is refused rather than quietly overwriting whatever
   * somebody else changed in the meantime. A 409 says exactly that, and the
   * only honest response is to ask for a reload — retrying with the same stale
   * version would just fail again.
   */
  private saveEdit(asset: AssetDetail, assetCategoryId: number): void {
    this.assets
      .update(asset.id, {
        assetName: this.assetName().trim(),
        serialNumber: this.serialNumber().trim() || null,
        assetCategoryId,
        acquisitionDate: asset.acquisitionDate,
        calibrationStartDate: null,
        calibrationEndDate: null,
        remarks: asset.remarks,
        rowVersion: asset.rowVersion,
      })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.toast.success(`${this.assetNumber().trim()} updated`);
          this.visible.set(false);
          this.refresh.bump();
          this.saved.emit();
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.error.set(
            isConflict(error)
              ? 'Somebody else changed this asset while you were editing. Close and reopen it to see their version.'
              : 'The asset could not be saved.',
          );
        },
      });
  }

  private reset(): void {
    this.assetNumber.set('');
    this.assetName.set('');
    this.serialNumber.set('');
    this.purchaseCost.set(null);
  }
}
