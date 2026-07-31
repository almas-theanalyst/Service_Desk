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
import { of } from 'rxjs';
import {
  DxButtonModule,
  DxCheckBoxModule,
  DxDateBoxModule,
  DxNumberBoxModule,
  DxPopupModule,
  DxSelectBoxModule,
  DxTextBoxModule,
} from 'devextreme-angular';
import { DxTemplateModule } from 'devextreme-angular/core';

import { ContractsApi, OrganizationApi } from '../../core/api/api.contracts';
import { ContractType } from '../../core/api/models';
import type { ContractDetail } from '../../core/api/models';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';

// Mutable on purpose: DevExtreme types every `items` input as `any[]`, and a
// `readonly` array is not assignable to it. The value submitted is the enum's
// name — the API serialises enums by name, not by ordinal.
const TYPE_OPTIONS: { label: string; value: ContractType }[] = [
  { label: 'AMC', value: ContractType.AMC },
  { label: 'License', value: ContractType.License },
  { label: 'Lease', value: ContractType.Lease },
  { label: 'Support', value: ContractType.Support },
];

/**
 * Registering a contract or AMC.
 *
 * The type select shows the words a coverage manager thinks in — AMC,
 * License, Lease, Support — and submits the `ContractType` name the API
 * binds from JSON, because responses carry display strings but requests never
 * do (models.ts). Start and end are kept as `Date | null` signals rather than
 * strings for the same reason `AllocateDialog` does: `dx-date-box` emits
 * `string | number | Date | null`, and normalising to one shape here means the
 * submit path only ever formats a `Date`, once.
 *
 * Success does not say "contract created" and stop there — it says the
 * reminder job will track the expiry, because that scan (60/30/15/7 days,
 * `ContractReminderLogs`) is the entire reason a contract's end date matters
 * to anyone after this dialog closes.
 */
/** A 409 from the concurrency check, as HttpClient surfaces it. */
function isConflict(error: unknown): boolean {
  return typeof error === 'object' && error !== null && (error as { status?: number }).status === 409;
}

@Component({
  selector: 'ams-contract-form-dialog',
  imports: [
    DxButtonModule,
    DxCheckBoxModule,
    DxDateBoxModule,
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
      [title]="editing() ? 'Edit contract' : 'New contract'"
      [width]="440"
      [height]="'auto'"
      [showCloseButton]="true"
      [hideOnOutsideClick]="true"
    >
      <div *dxTemplate="let data of 'content'" class="form">
        <div class="row">
          <label class="field">
            <span class="field__label">Contract number</span>
            <dx-text-box
              [value]="contractNumber()"
              (valueChange)="contractNumber.set($event)"
              valueChangeEvent="input"
              placeholder="e.g. CON-2026-04"
            />
          </label>

          <label class="field">
            <span class="field__label">Type</span>
            <dx-select-box
              [items]="typeOptions"
              displayExpr="label"
              valueExpr="value"
              [value]="contractType()"
              (valueChange)="contractType.set($event)"
            />
          </label>
        </div>

        <label class="field">
          <span class="field__label">Contract name</span>
          <dx-text-box
            [value]="contractName()"
            (valueChange)="contractName.set($event)"
            valueChangeEvent="input"
            placeholder="e.g. Laptop AMC 2026"
          />
        </label>

        <label class="field">
          <span class="field__label">Vendor</span>
          <dx-select-box
            [items]="vendorItems()"
            displayExpr="vendorName"
            valueExpr="id"
            [value]="vendorId()"
            (valueChange)="vendorId.set($event)"
            [showClearButton]="true"
            placeholder="No vendor"
          />
        </label>

        <div class="row">
          <label class="field">
            <span class="field__label">Start date</span>
            <dx-date-box
              type="date"
              [value]="$any(startDate())"
              (valueChange)="setStartDate($event)"
              displayFormat="d MMM yyyy"
            />
          </label>

          <label class="field">
            <span class="field__label">End date</span>
            <dx-date-box
              type="date"
              [value]="$any(endDate())"
              (valueChange)="setEndDate($event)"
              displayFormat="d MMM yyyy"
            />
          </label>
        </div>

        <div class="row">
          <label class="field">
            <span class="field__label">Contract value</span>
            <dx-number-box
              [value]="$any(contractValue())"
              (valueChange)="contractValue.set($event)"
              format="₹ #,##0"
              [min]="0"
              [showClearButton]="true"
            />
          </label>

          <label class="field field--check">
            <dx-check-box
              text="Auto-renew"
              [value]="autoRenew()"
              (valueChange)="autoRenew.set($event === true)"
            />
          </label>
        </div>

        @if (error(); as message) {
          <p class="error" role="alert">{{ message }}</p>
        }

        <div class="actions">
          <dx-button stylingMode="outlined" text="Cancel" (onClick)="visible.set(false)" />
          <dx-button
            type="default"
            stylingMode="contained"
            [text]="busy() ? 'Adding…' : 'Add contract'"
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

    .field--check {
      justify-content: flex-end;
      padding-bottom: 0.4375rem;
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
export class ContractFormDialog {
  private readonly contracts = inject(ContractsApi);
  private readonly organization = inject(OrganizationApi);
  private readonly refresh = inject(RefreshBus);
  private readonly toast = inject(ToastService);

  /**
   * The contract being corrected, by id, or null to register a new one.
   *
   * The detail is read fresh rather than taken from the list row, for two
   * reasons: the row carries no rowVersion, and editing against a copy that has
   * been sitting on screen invites a conflict the user could have avoided by
   * seeing the current values first.
   */
  readonly contractId = input<number | null>(null);

  readonly visible = model(false);

  readonly created = output<void>();

  readonly saved = output<void>();

  protected readonly typeOptions = TYPE_OPTIONS;

  protected readonly editing = computed(() => this.contractId() !== null);

  private readonly detail = rxResource({
    params: () => this.contractId(),
    stream: ({ params }) =>
      params === null ? of(null) : this.contracts.get(params),
  });

  /** Fills the form once the current values arrive. */
  private readonly prefill = effect(() => {
    const contract = this.detail.value();

    if (!contract) {
      return;
    }

    this.contractNumber.set(contract.contractNumber);
    this.contractName.set(contract.contractName);
    // Both dates: submit validates that the end follows the start, so leaving
    // the start empty would refuse an edit on a field nobody touched.
    this.startDate.set(new Date(contract.startDate));
    this.endDate.set(new Date(contract.endDate));
    this.contractValue.set(contract.contractValue);
    this.autoRenew.set(contract.autoRenew);
  });

  protected readonly contractNumber = signal('');
  protected readonly contractName = signal('');
  protected readonly contractType = signal<ContractType>(ContractType.AMC);
  protected readonly vendorId = signal<number | null>(null);
  protected readonly startDate = signal<Date | null>(null);
  protected readonly endDate = signal<Date | null>(null);
  protected readonly contractValue = signal<number | null>(null);
  protected readonly autoRenew = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  private readonly vendors = rxResource({
    stream: () => this.organization.vendors(),
  });

  /** Mutable copy: DevExtreme types `items` as `any[]`, the clients return readonly. */
  protected readonly vendorItems = computed(() => [...(this.vendors.value() ?? [])]);

  protected setStartDate(value: string | number | Date | null): void {
    this.startDate.set(value ? new Date(value) : null);
  }

  protected setEndDate(value: string | number | Date | null): void {
    this.endDate.set(value ? new Date(value) : null);
  }

  protected submit(): void {
    if (!this.contractNumber().trim() || !this.contractName().trim()) {
      this.error.set('Contract number and name are required.');
      return;
    }

    const start = this.startDate();
    const end = this.endDate();

    if (!start || !end) {
      this.error.set('Start and end dates are required.');
      return;
    }

    if (end.getTime() <= start.getTime()) {
      this.error.set('End date must be after the start date.');
      return;
    }

    this.busy.set(true);
    this.error.set(null);

    const editing = this.detail.value();

    if (editing) {
      this.saveEdit(editing, end);

      return;
    }

    this.contracts
      .create({
        contractNumber: this.contractNumber().trim(),
        contractName: this.contractName().trim(),
        contractType: this.contractType(),
        vendorId: this.vendorId(),
        startDate: start.toISOString().slice(0, 10),
        endDate: end.toISOString().slice(0, 10),
        contractValue: this.contractValue(),
        autoRenew: this.autoRenew(),
      })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.toast.success(
            `${this.contractName().trim()} added — the expiry reminder job will track it from here.`,
          );
          this.reset();
          this.visible.set(false);
          this.refresh.bump();
          this.created.emit();
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.toast.failure(error, 'The contract could not be created.');
        },
      });
  }

  /**
   * Saves a correction.
   *
   * Sends the rowVersion the row was listed with, so an edit made against a
   * stale copy is refused rather than overwriting whatever somebody else
   * changed. A 409 means exactly that, and the honest answer is to reload
   * rather than retry with the same version.
   */
  private saveEdit(contract: ContractDetail, end: Date): void {
    this.contracts
      .update(contract.id, {
        contractName: this.contractName().trim(),
        vendorId: this.vendorId(),
        startDate: contract.startDate,
        endDate: end.toISOString().slice(0, 10),
        contractValue: this.contractValue(),
        licensedSeats: null,
        autoRenew: this.autoRenew(),
        remarks: null,
        rowVersion: contract.rowVersion,
      })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.toast.success(`${this.contractName().trim()} updated`);
          this.visible.set(false);
          this.refresh.bump();
          this.saved.emit();
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.error.set(
            isConflict(error)
              ? 'Somebody else changed this contract while you were editing. Close and reopen it to see their version.'
              : 'The contract could not be saved.',
          );
        },
      });
  }

  private reset(): void {
    this.contractNumber.set('');
    this.contractName.set('');
    this.contractType.set(ContractType.AMC);
    this.vendorId.set(null);
    this.startDate.set(null);
    this.endDate.set(null);
    this.contractValue.set(null);
    this.autoRenew.set(false);
  }
}
