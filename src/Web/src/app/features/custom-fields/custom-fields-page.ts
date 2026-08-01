import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import {
  DxButtonModule,
  DxCheckBoxModule,
  DxSelectBoxModule,
  DxTextBoxModule,
} from 'devextreme-angular';

import { AssetsApi, CustomFieldsApi } from '../../core/api/api.contracts';
import type { CustomFieldDetail, CustomFieldType } from '../../core/api/models';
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
      <!-- Names for the strip, ids for the request: the filter is a list of
           words, the API takes a key, and mapping between them here keeps the
           shared control from having to know about either. -->
      <ams-segmented-filter [options]="categoryNames()" [value]="categoryLabel()" (valueChange)="selectCategory($event)" />
    </ams-page-header>

    <div class="ams-toolbar">
      <dx-text-box
        class="ams-toolbar__grow"
        [value]="fieldName()"
        (valueChange)="fieldName.set($event)"
        valueChangeEvent="input"
        [placeholder]="'Field name for ' + categoryLabel() + '…'"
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
        [message]="'Add the first field ' + categoryLabel() + ' assets should capture.'"
      />
    } @else {
      <ams-entity-grid
        [data]="rows()"
        [columns]="columns"
        [actions]="actions"
        [allowExport]="true"
        exportName="ams-custom-fields"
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
    /* Only what is this page's own: the type picker needs a fixed width so the
       name field beside it can take the rest of the row. */
    .add-row__type {
      width: 9.375rem;
    }
  `,
})
export class CustomFieldsPage {
  private readonly fields = inject(CustomFieldsApi);
  private readonly assets = inject(AssetsApi);
  private readonly refresh = inject(RefreshBus);
  private readonly toast = inject(ToastService);

  private readonly categoriesResource = rxResource({
    stream: () => this.assets.categories(),
  });

  protected readonly categories = computed(() => [...(this.categoriesResource.value() ?? [])]);

  protected readonly categoryNames = computed(() => this.categories().map((c) => c.categoryName));

  protected selectCategory(categoryName: string): void {
    this.categoryId.set(
      this.categories().find((category) => category.categoryName === categoryName)?.id ?? null,
    );
  }

  protected readonly fieldTypes = [...FIELD_TYPES];

  protected readonly columns = COLUMNS;

  protected readonly categoryId = signal<number | null>(null);

  protected readonly fieldName = signal('');

  protected readonly fieldType = signal<CustomFieldType>('Text');

  protected readonly isRequired = signal(false);

  protected readonly busy = signal(false);

  protected readonly confirmOpen = signal(false);

  private readonly pendingRetire = signal<CustomFieldDetail | null>(null);

  /**
   * Every definition, filtered here.
   *
   * The server returns the whole list in one call — it is reference data
   * measured in dozens — so switching category is instant instead of a request
   * that makes the grid blink.
   */
  private readonly list = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.fields.list(),
  });

  protected readonly categoryLabel = computed(
    () =>
      this.categories().find((category) => category.id === this.categoryId())?.categoryName ??
      'this category',
  );

  protected readonly rows = computed(() =>
    (this.list.value() ?? [])
      .filter((field) => this.categoryId() === null || field.assetCategoryId === this.categoryId())
      .map((field) => ({
      ...field,
        requirementLabel: field.isRequired ? 'Required' : 'Optional',
      })),
  );

  protected readonly confirmMessage = computed(() => {
    const field = this.pendingRetire();
    return field
      ? `"${field.fieldName}" will stop appearing on new assets in this category. Values already captured against it stay on their assets — the field is retired, not deleted, because deleting it would orphan those values.`
      : '';
  });

  protected create(): void {
    const fieldName = this.fieldName().trim();
    const assetCategoryId = this.categoryId();

    if (!fieldName || assetCategoryId === null) {
      return;
    }

    this.busy.set(true);

    this.fields
      .create({
        assetCategoryId,
        fieldName,
        displayLabel: fieldName,
        fieldType: this.fieldType(),
        isRequired: this.isRequired(),
        minValue: null,
        maxValue: null,
        validationRegex: null,
        displayOrder: 0,
      })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.fieldName.set('');
          this.isRequired.set(false);
          this.toast.success(`"${fieldName}" added to ${this.categoryLabel()}.`);
          this.refresh.bump();
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.toast.failure(error, 'The field could not be added.');
        },
      });
  }

  protected askRetire(field: CustomFieldDetail): void {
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
