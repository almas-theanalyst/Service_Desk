import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import {
  DxButtonModule,
  DxCheckBoxModule,
  DxSelectBoxModule,
  DxTextBoxModule,
} from 'devextreme-angular';

import { CustomFieldsApi } from '../../core/api/api.contracts';
import { ASSET_CATEGORIES } from '../../core/api/mock/mock-store';
import type { CustomFieldDefinition, CustomFieldType } from '../../core/api/models';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';
import { ConfirmDialog } from '../../shared/ui/confirm-dialog';
import { AmsGridColumn, EntityGrid } from '../../shared/ui/entity-grid';
import { EmptyState } from '../../shared/ui/empty-state';
import { PageHeader } from '../../shared/ui/page-header';
import { SegmentedFilter } from '../../shared/ui/segmented-filter';

const FIELD_TYPES: readonly CustomFieldType[] = [
  'Text',
  'Number',
  'Percentage',
  'Date',
  'Boolean',
  'Dropdown',
];

const COLUMNS: readonly AmsGridColumn[] = [
  { dataField: 'fieldName', caption: 'Field', kind: 'strong' },
  { dataField: 'fieldType', caption: 'Type', width: 140, kind: 'mono' },
  { dataField: 'requirementLabel', caption: 'Validation', width: 120, allowSorting: false },
];

/**
 * The definitions that shape the asset form's per-category fields.
 *
 * One category is selected at a time and drives both the grid and the add row,
 * mirroring how `AssetFormDialog` later reads the same list to build itself —
 * a field defined here for "Laptop" is a field a laptop's form grows tomorrow,
 * with no code change either side.
 *
 * Retiring rather than deleting is enforced by the API (`CustomFieldsApi.retire`);
 * the confirmation here exists so the person clicking it reads why before they
 * commit, not to add a second gate the server does not have.
 */
@Component({
  selector: 'ams-custom-fields-page',
  imports: [
    ConfirmDialog,
    DxButtonModule,
    DxCheckBoxModule,
    DxSelectBoxModule,
    DxTextBoxModule,
    EmptyState,
    EntityGrid,
    PageHeader,
    SegmentedFilter,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ams-page-header title="Custom fields">
      <ams-segmented-filter [options]="categories" [(value)]="category" />
    </ams-page-header>

    <div class="add-row">
      <dx-text-box
        class="add-row__name"
        [value]="fieldName()"
        (valueChange)="fieldName.set($event)"
        valueChangeEvent="input"
        [placeholder]="'Field name for ' + category() + '…'"
      />
      <dx-select-box
        class="add-row__type"
        [items]="fieldTypes"
        [value]="fieldType()"
        (valueChange)="fieldType.set($any($event))"
      />
      <dx-check-box
        text="Required"
        [value]="isRequired()"
        (valueChange)="isRequired.set($any($event) ?? false)"
      />
      <dx-button
        type="default"
        stylingMode="contained"
        text="Add field"
        [disabled]="busy() || !fieldName().trim()"
        (onClick)="create()"
      />
    </div>

    @if (rows().length === 0) {
      <ams-empty-state
        title="No fields for this category"
        [message]="'Add the first field ' + category() + ' assets should capture.'"
      />
    } @else {
      <ams-entity-grid
        [data]="rows()"
        [columns]="columns"
        [actions]="actions"
        noDataText="No fields defined."
      />
    }

    <ng-template #actions let-cell>
      <dx-button stylingMode="outlined" text="Retire" (onClick)="askRetire(cell.data)" />
    </ng-template>

    <ams-confirm-dialog
      [(visible)]="confirmOpen"
      title="Retire this field?"
      [message]="confirmMessage()"
      confirmLabel="Retire field"
      (confirmed)="confirmRetire()"
    />
  `,
  styles: `
    .add-row {
      display: flex;
      align-items: center;
      gap: 0.5rem;
      margin-bottom: 0.75rem;
      flex-wrap: wrap;
    }

    .add-row__name {
      width: 16.25rem;
    }

    .add-row__type {
      width: 9.375rem;
    }
  `,
})
export class CustomFieldsPage {
  private readonly fields = inject(CustomFieldsApi);
  private readonly refresh = inject(RefreshBus);
  private readonly toast = inject(ToastService);

  protected readonly categories = [...ASSET_CATEGORIES];

  protected readonly fieldTypes = [...FIELD_TYPES];

  protected readonly columns = COLUMNS;

  protected readonly category = signal<string>(ASSET_CATEGORIES[0]);

  protected readonly fieldName = signal('');

  protected readonly fieldType = signal<CustomFieldType>('Text');

  protected readonly isRequired = signal(false);

  protected readonly busy = signal(false);

  protected readonly confirmOpen = signal(false);

  private readonly pendingRetire = signal<CustomFieldDefinition | null>(null);

  private readonly list = rxResource({
    params: () => ({ category: this.category(), version: this.refresh.version() }),
    stream: ({ params }) => this.fields.list(params.category),
  });

  protected readonly rows = computed(() =>
    (this.list.value() ?? []).map((field) => ({
      ...field,
      requirementLabel: field.isRequired ? 'Required' : 'Optional',
    })),
  );

  protected readonly confirmMessage = computed(() => {
    const field = this.pendingRetire();
    return field
      ? `"${field.fieldName}" will stop appearing on new ${field.categoryName} assets. Values already captured against it stay on their assets but the field itself is retired, not deleted — deleting it would orphan those values.`
      : '';
  });

  protected create(): void {
    const fieldName = this.fieldName().trim();

    if (!fieldName) {
      return;
    }

    this.busy.set(true);

    this.fields
      .create({
        categoryName: this.category(),
        fieldName,
        fieldType: this.fieldType(),
        isRequired: this.isRequired(),
      })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.fieldName.set('');
          this.isRequired.set(false);
          this.toast.success(`"${fieldName}" added to ${this.category()}.`);
          this.refresh.bump();
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.toast.failure(error, 'The field could not be added.');
        },
      });
  }

  protected askRetire(field: CustomFieldDefinition): void {
    this.pendingRetire.set(field);
    this.confirmOpen.set(true);
  }

  protected confirmRetire(): void {
    const field = this.pendingRetire();

    if (!field) {
      return;
    }

    this.fields.retire(field.id).subscribe({
      next: () => {
        this.toast.success(`"${field.fieldName}" retired.`);
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'The field could not be retired.'),
    });
  }
}
