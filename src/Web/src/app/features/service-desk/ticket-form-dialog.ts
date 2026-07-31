import { ChangeDetectionStrategy, Component, computed, inject, model, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import {
  DxButtonModule,
  DxPopupModule,
  DxSelectBoxModule,
  DxTextAreaModule,
  DxTextBoxModule,
} from 'devextreme-angular';
import { DxTemplateModule } from 'devextreme-angular/core';

import { AssetsApi, ServiceDeskApi } from '../../core/api/api.contracts';
import { RequestKind, RequestPriority } from '../../core/api/models';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';

/** The API serialises these enums by name, so the value submitted is the word itself. */
const KIND_ITEMS: { value: RequestKind; text: string }[] = [
  { value: RequestKind.SupportTicket, text: 'Support ticket' },
  { value: RequestKind.AssetIssue, text: 'Asset issue' },
  { value: RequestKind.NewService, text: 'New service' },
];

const PRIORITY_ITEMS: { value: RequestPriority; text: string }[] = [
  { value: RequestPriority.Low, text: 'Low' },
  { value: RequestPriority.Medium, text: 'Medium' },
  { value: RequestPriority.High, text: 'High' },
  { value: RequestPriority.Critical, text: 'Critical' },
];

/**
 * Raising a ticket.
 *
 * The kind and priority select boxes carry the numeric enum value with the
 * label as display text only — the API registers no string-enum converter, so
 * a select box that submitted the name instead of the number would fail model
 * binding on every ticket raised.
 *
 * The asset lookup appears only for `AssetIssue`. Most tickets are not about a
 * specific asset, and a required "which asset" field on every ticket is a field
 * most requesters would fill in with a guess just to get past it.
 */
@Component({
  selector: 'ams-ticket-form-dialog',
  imports: [
    DxButtonModule,
    DxPopupModule,
    DxSelectBoxModule,
    DxTemplateModule,
    DxTextAreaModule,
    DxTextBoxModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <dx-popup
      [visible]="visible()"
      (visibleChange)="visible.set($event)"
      title="New ticket"
      [width]="440"
      [height]="'auto'"
      [showCloseButton]="true"
      [hideOnOutsideClick]="true"
    >
      <div *dxTemplate="let data of 'content'" class="form">
        <label class="field">
          <span class="field__label">Subject</span>
          <dx-text-box
            [value]="subject()"
            (valueChange)="subject.set($event)"
            valueChangeEvent="input"
            placeholder="Describe the issue or request"
          />
        </label>

        <div class="row">
          <label class="field">
            <span class="field__label">Kind</span>
            <dx-select-box
              [items]="kindItems"
              displayExpr="text"
              valueExpr="value"
              [value]="kind()"
              (valueChange)="kind.set($event)"
            />
          </label>

          <label class="field">
            <span class="field__label">Priority</span>
            <dx-select-box
              [items]="priorityItems"
              displayExpr="text"
              valueExpr="value"
              [value]="priority()"
              (valueChange)="priority.set($event)"
            />
          </label>
        </div>

        <div class="row">
          <label class="field">
            <span class="field__label">Category</span>
            <dx-select-box
              [items]="categoryItems()"
              displayExpr="categoryName"
              valueExpr="id"
              [value]="categoryId()"
              (valueChange)="selectCategory($event)"
              [showClearButton]="true"
              placeholder="Unclassified"
            />
          </label>

          <label class="field">
            <span class="field__label">Subcategory</span>
            <dx-select-box
              [items]="subCategoryItems()"
              displayExpr="subCategoryName"
              valueExpr="id"
              [value]="subCategoryId()"
              (valueChange)="subCategoryId.set($event)"
              [showClearButton]="true"
              [disabled]="categoryId() === null"
              placeholder="None"
            />
          </label>
        </div>

        @if (isAssetIssue()) {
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
              [showClearButton]="true"
              placeholder="Which asset is this about"
            />
          </label>
        }

        <label class="field">
          <span class="field__label">Description (optional)</span>
          <dx-text-area
            [value]="description()"
            (valueChange)="description.set($event)"
            valueChangeEvent="input"
            [height]="88"
            placeholder="Anything the assignee should know"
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
            [text]="busy() ? 'Raising…' : 'Raise ticket'"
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
export class TicketFormDialog {
  private readonly desk = inject(ServiceDeskApi);
  private readonly assets = inject(AssetsApi);
  private readonly refresh = inject(RefreshBus);
  private readonly toast = inject(ToastService);

  readonly visible = model(false);

  readonly created = output<void>();

  protected readonly kindItems = KIND_ITEMS;
  protected readonly priorityItems = PRIORITY_ITEMS;

  protected readonly subject = signal('');
  protected readonly description = signal('');
  protected readonly kind = signal<RequestKind>(RequestKind.SupportTicket);
  protected readonly priority = signal<RequestPriority>(RequestPriority.Medium);

  protected readonly categoryId = signal<number | null>(null);

  protected readonly subCategoryId = signal<number | null>(null);

  private readonly categoriesResource = rxResource({
    stream: () => this.desk.categories(),
  });

  protected readonly categoryItems = computed(() => [...(this.categoriesResource.value() ?? [])]);

  /** The chosen category's children, so the second box cannot offer a foreign one. */
  protected readonly subCategoryItems = computed(() => [
    ...(this.categoryItems().find((category) => category.id === this.categoryId())?.subCategories ??
      []),
  ]);

  /**
   * Changing the category clears the subcategory.
   *
   * Leaving it would post a pair the server rejects — a subcategory that
   * belongs to a different category classifies the ticket as two unrelated
   * things at once.
   */
  protected selectCategory(categoryId: number | null): void {
    this.categoryId.set(categoryId);
    this.subCategoryId.set(null);
  }
  protected readonly assetId = signal<number | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly isAssetIssue = computed(() => this.kind() === RequestKind.AssetIssue);

  private readonly assetOptions = rxResource({
    stream: () => this.assets.list({ take: 500 }),
  });

  /** Mutable copy: DevExtreme types `items` as `any[]`, the client returns readonly. */
  protected readonly assetItems = computed(() => [...(this.assetOptions.value()?.items ?? [])]);

  protected submit(): void {
    if (!this.subject().trim()) {
      this.error.set('Describe the issue or request.');
      return;
    }

    this.busy.set(true);
    this.error.set(null);

    this.desk
      .create({
        kind: this.kind(),
        subject: this.subject().trim(),
        description: this.description().trim() || null,
        priority: this.priority(),
        assetId: this.isAssetIssue() ? this.assetId() : null,
        onBehalfOfEmployeeId: null,
        // Classification is optional: somebody reporting a broken laptop at
        // 8am should not be blocked on picking the right taxonomy.
        requestCategoryId: this.categoryId(),
        requestSubCategoryId: this.subCategoryId(),
      })
      .subscribe({
        next: (requestNumber) => {
          this.busy.set(false);
          this.toast.success(`Ticket ${requestNumber} raised`);
          this.reset();
          this.visible.set(false);
          this.refresh.bump();
          this.created.emit();
        },
        error: (error: unknown) => {
          this.busy.set(false);
          const message =
            error instanceof Error && error.message ? error.message : 'The ticket could not be raised.';
          this.error.set(message);
          this.toast.failure(error, 'The ticket could not be raised.');
        },
      });
  }

  private reset(): void {
    this.subject.set('');
    this.description.set('');
    this.kind.set(RequestKind.SupportTicket);
    this.priority.set(RequestPriority.Medium);
    this.assetId.set(null);
  }
}
