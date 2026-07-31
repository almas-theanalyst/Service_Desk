import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import {
  DxButtonModule,
  DxPopupModule,
  DxSelectBoxModule,
  DxTextBoxModule,
} from 'devextreme-angular';
import { DxTemplateModule } from 'devextreme-angular/core';

import { AssetsApi, DevicesApi, OrganizationApi } from '../../core/api/api.contracts';
import type { DiscoveredDeviceRow } from '../../core/api/models';
import { ToastService } from '../../core/ui/toast.service';

/**
 * Turning a discovered machine into an asset.
 *
 * The three things the agent cannot know are asked for here: the asset number
 * the organisation files it under, the category it belongs to, and the branch it
 * sits in. Everything else — hostname, serial, make, model, OS — comes off the
 * discovery row, because the machine already reported it and retyping it is how
 * a register acquires two spellings of the same laptop.
 *
 * The asset is created In Stock and unheld. What a machine reports says nothing
 * about who uses it, and a holder nobody approved is worse than a blank field.
 */
@Component({
  selector: 'ams-register-device-dialog',
  imports: [DxButtonModule, DxPopupModule, DxSelectBoxModule, DxTemplateModule, DxTextBoxModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <dx-popup
      [visible]="true"
      (visibleChange)="onVisibleChange($event)"
      title="Register discovered device"
      [width]="440"
      [height]="'auto'"
      [showCloseButton]="true"
      [hideOnOutsideClick]="true"
    >
      <div *dxTemplate="let data of 'content'" class="form">
        <p class="reported">
          {{ device().hostname }}
          @if (device().serialNumber) {
            · SN {{ device().serialNumber }}
          }
          @if (device().operatingSystem) {
            · {{ device().operatingSystem }}
          }
        </p>

        <label class="field">
          <span class="field__label">Asset number</span>
          <dx-text-box
            [value]="assetNumber()"
            (valueChange)="assetNumber.set($event)"
            valueChangeEvent="input"
            placeholder="e.g. LAP-2026-0184"
          />
        </label>

        <label class="field">
          <span class="field__label">Category</span>
          <dx-select-box
            [items]="categoryItems()"
            displayExpr="categoryName"
            valueExpr="id"
            [value]="categoryId()"
            (valueChange)="categoryId.set($event)"
            placeholder="Choose a category"
          />
        </label>

        <label class="field">
          <span class="field__label">Branch</span>
          <dx-select-box
            [items]="locationItems()"
            displayExpr="locationName"
            valueExpr="id"
            [value]="locationId()"
            (valueChange)="locationId.set($event)"
            [showClearButton]="true"
            placeholder="Unassigned"
          />
        </label>

        <div class="actions">
          <dx-button stylingMode="outlined" text="Cancel" (onClick)="cancelled.emit()" />
          <dx-button
            stylingMode="contained"
            type="default"
            text="Register"
            [disabled]="!canSubmit() || submitting()"
            (onClick)="submit()"
          />
        </div>
      </div>
    </dx-popup>
  `,
  styles: `
    .form {
      display: grid;
      gap: 1rem;
    }

    .reported {
      margin: 0;
      color: var(--ams-text-muted);
      font-family: var(--ams-font-mono);
      font-size: 0.85rem;
    }

    .field {
      display: grid;
      gap: 0.35rem;
    }

    .field__label {
      color: var(--ams-text-muted);
      font-size: 0.8rem;
    }

    .actions {
      display: flex;
      justify-content: flex-end;
      gap: 0.5rem;
    }
  `,
})
export class RegisterDeviceDialog {
  private readonly devices = inject(DevicesApi);
  private readonly organization = inject(OrganizationApi);
  private readonly assets = inject(AssetsApi);
  private readonly toast = inject(ToastService);

  readonly device = input.required<DiscoveredDeviceRow>();

  readonly registered = output<void>();
  readonly cancelled = output<void>();

  protected readonly assetNumber = signal('');
  protected readonly categoryId = signal<number | null>(null);
  protected readonly locationId = signal<number | null>(null);
  protected readonly submitting = signal(false);

  private readonly locationsResource = rxResource({
    stream: () => this.organization.locations(),
  });

  private readonly categoriesResource = rxResource({
    stream: () => this.assets.categories(),
  });

  protected readonly locationItems = computed(() => [...(this.locationsResource.value() ?? [])]);

  protected readonly categoryItems = computed(() => [...(this.categoriesResource.value() ?? [])]);

  protected readonly canSubmit = computed(
    () => this.assetNumber().trim().length > 0 && this.categoryId() !== null,
  );

  protected onVisibleChange(visible: boolean): void {
    if (!visible) {
      this.cancelled.emit();
    }
  }

  protected submit(): void {
    const categoryId = this.categoryId();

    if (!this.canSubmit() || categoryId === null) {
      return;
    }

    this.submitting.set(true);

    this.devices
      .register(this.device().id, {
        assetNumber: this.assetNumber().trim(),
        assetCategoryId: categoryId,
        locationId: this.locationId(),
      })
      .subscribe({
        next: () => {
          this.submitting.set(false);
          this.registered.emit();
        },
        error: (error: unknown) => {
          this.submitting.set(false);
          // A duplicate asset number comes back as a conflict, and the server's
          // wording names the number — more useful than "could not register".
          this.toast.failure(error, 'The device could not be registered.');
        },
      });
  }
}
