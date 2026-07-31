import { ChangeDetectionStrategy, Component, computed, effect, inject, input, model, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Observable } from 'rxjs';
import {
  DxButtonModule,
  DxPopupModule,
  DxSelectBoxModule,
  DxTextBoxModule,
} from 'devextreme-angular';
import { DxTemplateModule } from 'devextreme-angular/core';

import { OrganizationApi } from '../../core/api/api.contracts';
import type { EmployeeListItem, LocationListItem, VendorListItem } from '../../core/api/models';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';

/** Which of the three master lists is being corrected. */
export type MasterKind = 'Locations' | 'Vendors' | 'Employees';

/** The row being edited, or null to add a new one. */
export type MasterRow = LocationListItem | VendorListItem | EmployeeListItem | null;

/**
 * Correcting master data.
 *
 * Most of this arrives from SAP and the HR feed and should be corrected there.
 * These endpoints exist for the cases where it cannot be: a branch renamed
 * locally, a vendor's contact who left, an employee record that arrived with a
 * typo and blocks an allocation until somebody fixes it.
 *
 * One dialog for all three because each is four or five fields and three
 * near-identical components would drift. Which fields appear is decided by the
 * kind, not by a chain of optional inputs.
 *
 * Employees are deactivated rather than deleted. An employee who has left still
 * holds the history of everything they were ever allocated, and removing the row
 * would orphan it.
 */
@Component({
  selector: 'ams-master-edit-dialog',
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
      [title]="title()"
      [width]="440"
      [height]="'auto'"
      [showCloseButton]="true"
      [hideOnOutsideClick]="true"
    >
      <div *dxTemplate="let data of 'content'" class="form">
        @if (kind() === 'Locations') {
          <label class="field">
            <span class="field__label">Branch code</span>
            <dx-text-box
              [value]="code()"
              (valueChange)="code.set($event)"
              valueChangeEvent="input"
              placeholder="e.g. BLR"
            />
            <span class="field__hint">Everything else joins on this, so changing it is rare.</span>
          </label>

          <label class="field">
            <span class="field__label">Branch name</span>
            <dx-text-box
              [value]="name()"
              (valueChange)="name.set($event)"
              valueChangeEvent="input"
            />
          </label>
        }

        @if (kind() === 'Vendors') {
          <label class="field">
            <span class="field__label">Vendor name</span>
            <dx-text-box
              [value]="name()"
              (valueChange)="name.set($event)"
              valueChangeEvent="input"
            />
          </label>

          <label class="field">
            <span class="field__label">Contact person</span>
            <dx-text-box
              [value]="contact()"
              (valueChange)="contact.set($event)"
              valueChangeEvent="input"
              placeholder="Optional"
            />
          </label>

          <div class="row">
            <label class="field">
              <span class="field__label">Phone</span>
              <dx-text-box
                [value]="phone()"
                (valueChange)="phone.set($event)"
                valueChangeEvent="input"
                placeholder="Optional"
              />
            </label>

            <label class="field">
              <span class="field__label">Email</span>
              <dx-text-box
                [value]="email()"
                (valueChange)="email.set($event)"
                valueChangeEvent="input"
                placeholder="Optional"
              />
            </label>
          </div>
        }

        @if (kind() === 'Employees') {
          <div class="row">
            <label class="field">
              <span class="field__label">Employee code</span>
              <dx-text-box
                [value]="code()"
                (valueChange)="code.set($event)"
                valueChangeEvent="input"
              />
            </label>

            <label class="field">
              <span class="field__label">Full name</span>
              <dx-text-box
                [value]="name()"
                (valueChange)="name.set($event)"
                valueChangeEvent="input"
              />
            </label>
          </div>

          <div class="row">
            <label class="field">
              <span class="field__label">Email</span>
              <dx-text-box
                [value]="email()"
                (valueChange)="email.set($event)"
                valueChangeEvent="input"
                placeholder="Optional"
              />
            </label>

            <label class="field">
              <span class="field__label">Phone</span>
              <dx-text-box
                [value]="phone()"
                (valueChange)="phone.set($event)"
                valueChangeEvent="input"
                placeholder="Optional"
              />
            </label>
          </div>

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
        }

        @if (error(); as message) {
          <p class="error">{{ message }}</p>
        }

        <div class="actions">
          <dx-button stylingMode="outlined" text="Cancel" (onClick)="visible.set(false)" />
          <dx-button
            type="default"
            stylingMode="contained"
            [text]="editing() ? 'Save' : 'Add'"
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

    .field__hint {
      font-size: 0.72rem;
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
export class MasterEditDialog {
  private readonly organization = inject(OrganizationApi);
  private readonly refresh = inject(RefreshBus);
  private readonly toast = inject(ToastService);

  readonly kind = input.required<MasterKind>();

  readonly row = input<MasterRow>(null);

  readonly visible = model(false);

  readonly saved = output<void>();

  protected readonly code = signal('');
  protected readonly name = signal('');
  protected readonly contact = signal('');
  protected readonly phone = signal('');
  protected readonly email = signal('');
  protected readonly locationId = signal<number | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  private readonly locationsResource = rxResource({
    stream: () => this.organization.locations(),
  });

  protected readonly locationItems = computed(() => [...(this.locationsResource.value() ?? [])]);

  protected readonly editing = computed(() => this.row() !== null);

  protected readonly title = computed(() => {
    const noun = this.kind() === 'Locations' ? 'branch' : this.kind() === 'Vendors' ? 'vendor' : 'employee';

    return this.editing() ? `Edit ${noun}` : `New ${noun}`;
  });

  protected readonly canSubmit = computed(() => {
    if (this.kind() === 'Employees') {
      return this.code().trim().length > 0 && this.name().trim().length > 0;
    }

    if (this.kind() === 'Locations') {
      return this.code().trim().length > 0 && this.name().trim().length > 0;
    }

    return this.name().trim().length > 0;
  });

  /** Fills the form from the row being corrected, before it is seen. */
  private readonly prefill = effect(() => {
    const row = this.row();

    if (row === null) {
      return;
    }

    if ('locationCode' in row) {
      this.code.set(row.locationCode);
      this.name.set(row.locationName);

      return;
    }

    if ('vendorName' in row) {
      this.name.set(row.vendorName);
      this.contact.set(row.contactPerson ?? '');
      this.phone.set(row.phone ?? '');

      return;
    }

    // The list row carries no contact details — the register shows who holds
    // what, not how to reach them — so those fields start blank on an edit and
    // are only sent when somebody fills them in.
    this.code.set(row.employeeCode);
    this.name.set(row.fullName);
  });

  protected submit(): void {
    if (!this.canSubmit()) {
      return;
    }

    this.busy.set(true);
    this.error.set(null);

    const row = this.row();

    switch (this.kind()) {
      case 'Locations':
        return this.save(
          row === null
            ? this.organization.addLocation(this.code().trim(), this.name().trim())
            : this.organization.updateLocation(row.id, {
                locationCode: this.code().trim(),
                locationName: this.name().trim(),
                isHeadOffice: 'isHeadOffice' in row ? row.isHeadOffice : false,
              }),
          'branch',
        );

      case 'Vendors':
        return this.save(
          row === null
            ? this.organization.addVendor(this.vendorRequest())
            : this.organization.updateVendor(row.id, this.vendorRequest()),
          'vendor',
        );

      default:
        return this.save(
          row === null
            ? this.organization.addEmployee(this.employeeRequest())
            : this.organization.updateEmployee(row.id, this.employeeRequest()),
          'employee',
        );
    }
  }

  private vendorRequest() {
    return {
      vendorName: this.name().trim(),
      contactPerson: this.contact().trim() || null,
      phone: this.phone().trim() || null,
      email: this.email().trim() || null,
    };
  }

  private employeeRequest() {
    return {
      employeeCode: this.code().trim(),
      fullName: this.name().trim(),
      email: this.email().trim() || null,
      phone: this.phone().trim() || null,
      departmentId: null,
      locationId: this.locationId(),
      reportingManagerId: null,
      rowVersion: null,
    };
  }

  private save(request: Observable<unknown>, noun: string): void {
    request.subscribe({
      next: () => {
        this.busy.set(false);
        this.toast.success(this.editing() ? `The ${noun} was updated.` : `The ${noun} was added.`);
        this.visible.set(false);
        this.refresh.bump();
        this.saved.emit();
      },
      error: (error: unknown) => {
        this.busy.set(false);
        // The server's own wording names the duplicate code or the bad email,
        // which is what the person needs in order to fix it.
        this.error.set(describe(error) ?? `The ${noun} could not be saved.`);
      },
    });
  }
}

/** The most specific message a failure carries. */
function describe(error: unknown): string | null {
  const body = (error as { error?: { detail?: string; title?: string } } | null)?.error;

  return body?.detail ?? body?.title ?? null;
}
