import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  model,
  output,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { DxButtonModule, DxDateBoxModule, DxPopupModule, DxSelectBoxModule } from 'devextreme-angular';
import { DxTemplateModule } from 'devextreme-angular/core';

import { AllocationsApi, OrganizationApi } from '../../core/api/api.contracts';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';

/**
 * Raising an allocation request.
 *
 * It requests; it does not allocate. The dialog says so in a sentence, because
 * an administrator who presses "Allocate" and finds the asset still in stock
 * concludes the button is broken rather than that an approval is outstanding.
 */
@Component({
  selector: 'ams-allocate-dialog',
  imports: [DxButtonModule, DxDateBoxModule, DxPopupModule, DxSelectBoxModule, DxTemplateModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <dx-popup
      [visible]="visible()"
      (visibleChange)="visible.set($event)"
      title="Allocate asset"
      [width]="420"
      [height]="'auto'"
      [showCloseButton]="true"
      [hideOnOutsideClick]="true"
    >
      <div *dxTemplate="let data of 'content'" class="form">
        <p class="lead">
          Allocating <b>{{ assetName() }}</b> ({{ assetNumber() }}). The request goes for approval
          first — the asset stays in stock until somebody approves it.
        </p>

        <label class="field">
          <span class="field__label">Employee</span>
          <dx-select-box
            [items]="employeeItems()"
            displayExpr="fullName"
            valueExpr="id"
            [value]="employeeId()"
            (valueChange)="employeeId.set($event)"
            [searchEnabled]="true"
            searchExpr="fullName"
            placeholder="Choose an employee"
          />
        </label>

        <label class="field">
          <span class="field__label">Expected return (optional)</span>
          <dx-date-box
            type="date"
            [value]="$any(expectedReturn())"
            (valueChange)="setExpectedReturn($event)"
            [showClearButton]="true"
            displayFormat="d MMM yyyy"
          />
        </label>

        @if (error(); as message) {
          <p class="error" role="alert">{{ message }}</p>
        }

        <div class="actions">
          <dx-button stylingMode="outlined" text="Cancel" (onClick)="visible.set(false)" />
          <dx-button
            type="default"
            stylingMode="contained"
            [text]="busy() ? 'Submitting…' : 'Submit for approval'"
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

    .lead {
      margin: 0;
      font-size: 0.78125rem;
      color: var(--ams-muted);
      line-height: 1.55;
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
export class AllocateDialog {
  private readonly allocations = inject(AllocationsApi);
  private readonly organization = inject(OrganizationApi);
  private readonly refresh = inject(RefreshBus);
  private readonly toast = inject(ToastService);

  readonly visible = model(false);

  readonly assetId = input.required<number>();
  readonly assetNumber = input.required<string>();
  readonly assetName = input.required<string>();

  readonly submitted = output<void>();

  protected readonly employeeId = signal<number | null>(null);
  protected readonly expectedReturn = signal<Date | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  private readonly employees = rxResource({
    stream: () => this.organization.employees(),
  });

  /**
   * Spread into a mutable array because DevExtreme's `items` is typed `any[]`.
   * The clients hand back `readonly` collections deliberately — a screen that
   * can sort a response in place has changed data nobody asked it to change.
   */
  protected readonly employeeItems = computed(() => [...(this.employees.value() ?? [])]);

  protected setExpectedReturn(value: string | number | Date | null): void {
    this.expectedReturn.set(value ? new Date(value) : null);
  }

  protected submit(): void {
    const employeeId = this.employeeId();

    if (employeeId === null) {
      this.error.set('Choose who the asset is going to.');
      return;
    }

    this.busy.set(true);
    this.error.set(null);

    const expected = this.expectedReturn();

    this.allocations
      .request({
        assetId: this.assetId(),
        employeeId,
        expectedReturnDate: expected ? expected.toISOString().slice(0, 10) : null,
      })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.toast.success('Sent for approval — see Allocations');
          this.visible.set(false);
          this.employeeId.set(null);
          this.expectedReturn.set(null);
          this.refresh.bump();
          this.submitted.emit();
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.error.set(
            error instanceof Error && error.message
              ? error.message
              : 'The request could not be raised.',
          );
        },
      });
  }
}
