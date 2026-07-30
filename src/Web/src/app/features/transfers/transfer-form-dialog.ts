import { ChangeDetectionStrategy, Component, computed, inject, model, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { DxButtonModule, DxPopupModule, DxSelectBoxModule, DxTextBoxModule } from 'devextreme-angular';
import { DxTemplateModule } from 'devextreme-angular/core';

import { AssetsApi, OrganizationApi, TransfersApi } from '../../core/api/api.contracts';
import { TransferType } from '../../core/api/models';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';

const TYPE_ITEMS: { value: TransferType; text: string }[] = [
  { value: TransferType.Employee, text: 'Employee' },
  { value: TransferType.Department, text: 'Department' },
  { value: TransferType.Branch, text: 'Branch' },
  { value: TransferType.CostCenter, text: 'Cost centre' },
];

/**
 * Raising a transfer request.
 *
 * The destination field is the point of this screen: a transfer to an employee
 * needs an employee, one to a branch needs a location, one to a cost centre is
 * free text, and showing all four at once would ask the requester to leave
 * three blank and trust the form to notice which one it read. The `@switch` on
 * `TransferType` keeps that trust unnecessary — only the field that matches is
 * on screen, and `submit()` sends only that one id, `null` in the other three,
 * because completing a transfer branches server-side on which one is set.
 */
@Component({
  selector: 'ams-transfer-form-dialog',
  imports: [DxButtonModule, DxPopupModule, DxSelectBoxModule, DxTemplateModule, DxTextBoxModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <dx-popup
      [visible]="visible()"
      (visibleChange)="visible.set($event)"
      title="New transfer"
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
            displayExpr="assetName"
            valueExpr="id"
            [value]="assetId()"
            (valueChange)="assetId.set($event)"
            [searchEnabled]="true"
            searchExpr="assetName"
            placeholder="Choose an asset"
          />
        </label>

        <label class="field">
          <span class="field__label">Transfer type</span>
          <dx-select-box
            [items]="typeItems"
            displayExpr="text"
            valueExpr="value"
            [value]="transferType()"
            (valueChange)="transferType.set($event)"
          />
        </label>

        @switch (transferType()) {
          @case (TransferType.Employee) {
            <label class="field">
              <span class="field__label">To employee</span>
              <dx-select-box
                [items]="employeeItems()"
                displayExpr="fullName"
                valueExpr="id"
                [value]="toEmployeeId()"
                (valueChange)="toEmployeeId.set($event)"
                [searchEnabled]="true"
                searchExpr="fullName"
                placeholder="Choose an employee"
              />
            </label>
          }
          @case (TransferType.Department) {
            <label class="field">
              <span class="field__label">To department</span>
              <dx-select-box
                [items]="departmentItems()"
                displayExpr="departmentName"
                valueExpr="id"
                [value]="toDepartmentId()"
                (valueChange)="toDepartmentId.set($event)"
                placeholder="Choose a department"
              />
            </label>
          }
          @case (TransferType.Branch) {
            <label class="field">
              <span class="field__label">To branch</span>
              <dx-select-box
                [items]="locationItems()"
                displayExpr="locationName"
                valueExpr="id"
                [value]="toLocationId()"
                (valueChange)="toLocationId.set($event)"
                placeholder="Choose a branch"
              />
            </label>
          }
          @case (TransferType.CostCenter) {
            <label class="field">
              <span class="field__label">Cost centre</span>
              <dx-text-box
                [value]="toCostCenter()"
                (valueChange)="toCostCenter.set($event)"
                valueChangeEvent="input"
                placeholder="e.g. CC-4021"
              />
            </label>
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
            [text]="busy() ? 'Submitting…' : 'Submit request'"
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

    .field {
      display: flex;
      flex-direction: column;
      gap: 0.3125rem;
    }

    .field__label {
      font-size: 0.6875rem;
      font-weight: 600;
      color: var(--ams-ink-dim);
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
export class TransferFormDialog {
  private readonly transfers = inject(TransfersApi);
  private readonly assets = inject(AssetsApi);
  private readonly organization = inject(OrganizationApi);
  private readonly refresh = inject(RefreshBus);
  private readonly toast = inject(ToastService);

  readonly visible = model(false);

  readonly created = output<void>();

  /** Exposed so the template's `@switch` can compare against the enum directly. */
  protected readonly TransferType = TransferType;

  protected readonly typeItems = TYPE_ITEMS;

  protected readonly assetId = signal<number | null>(null);
  protected readonly transferType = signal<TransferType>(TransferType.Employee);
  protected readonly toEmployeeId = signal<number | null>(null);
  protected readonly toDepartmentId = signal<number | null>(null);
  protected readonly toLocationId = signal<number | null>(null);
  protected readonly toCostCenter = signal('');
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  private readonly assetOptions = rxResource({ stream: () => this.assets.list({ take: 500 }) });
  private readonly employees = rxResource({ stream: () => this.organization.employees() });
  private readonly departments = rxResource({ stream: () => this.organization.departments() });
  private readonly locations = rxResource({ stream: () => this.organization.locations() });

  /** Mutable copies: DevExtreme types `items` as `any[]`, the clients return readonly. */
  protected readonly assetItems = computed(() => [...(this.assetOptions.value()?.items ?? [])]);
  protected readonly employeeItems = computed(() => [...(this.employees.value() ?? [])]);
  protected readonly departmentItems = computed(() => [...(this.departments.value() ?? [])]);
  protected readonly locationItems = computed(() => [...(this.locations.value() ?? [])]);

  protected submit(): void {
    const assetId = this.assetId();

    if (assetId === null) {
      this.error.set('Choose which asset is moving.');
      return;
    }

    const type = this.transferType();

    if (type === TransferType.Employee && this.toEmployeeId() === null) {
      this.error.set('Choose the employee this asset is going to.');
      return;
    }

    if (type === TransferType.Department && this.toDepartmentId() === null) {
      this.error.set('Choose the receiving department.');
      return;
    }

    if (type === TransferType.Branch && this.toLocationId() === null) {
      this.error.set('Choose the receiving branch.');
      return;
    }

    if (type === TransferType.CostCenter && !this.toCostCenter().trim()) {
      this.error.set('Enter the receiving cost centre.');
      return;
    }

    this.busy.set(true);
    this.error.set(null);

    this.transfers
      .create({
        assetId,
        transferType: type,
        toEmployeeId: type === TransferType.Employee ? this.toEmployeeId() : null,
        toDepartmentId: type === TransferType.Department ? this.toDepartmentId() : null,
        toLocationId: type === TransferType.Branch ? this.toLocationId() : null,
        toCostCenter: type === TransferType.CostCenter ? this.toCostCenter().trim() : null,
        remarks: null,
      })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.toast.success('Transfer request raised');
          this.reset();
          this.visible.set(false);
          this.refresh.bump();
          this.created.emit();
        },
        error: (error: unknown) => {
          this.busy.set(false);
          const message =
            error instanceof Error && error.message
              ? error.message
              : 'The transfer request could not be raised.';
          this.error.set(message);
          this.toast.failure(error, 'The transfer request could not be raised.');
        },
      });
  }

  private reset(): void {
    this.assetId.set(null);
    this.toEmployeeId.set(null);
    this.toDepartmentId.set(null);
    this.toLocationId.set(null);
    this.toCostCenter.set('');
  }
}
