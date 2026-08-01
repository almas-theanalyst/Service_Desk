import { CurrencyPipe, DatePipe, NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  input,
  output,
  viewChild,
} from '@angular/core';
import { DxDataGridComponent, DxDataGridModule } from 'devextreme-angular';
import type { ExportingEvent } from 'devextreme/ui/data_grid';
import { DxTemplateModule } from 'devextreme-angular/core';

import { PriorityDot } from './priority-dot';
import { StatusChip } from './status-chip';

/**
 * How a column should read, not what it contains.
 *
 * Twelve list screens render the same six kinds of cell: an identifier in mono,
 * a name in semibold, supporting text in dim ink, a status, a priority, a
 * number. Declaring the *kind* keeps all twelve consistent and means a change to
 * how, say, asset numbers look lands once.
 */
export interface AmsGridColumn {
  readonly dataField: string;
  readonly caption: string;
  readonly width?: number | string;
  /**
   * Floor for a column with no fixed width. Without one, a flexible column
   * sharing a row with several fixed ones collapses to nothing and the data
   * simply is not there — a failure that looks like missing data, not like a
   * layout problem, which is why it survives review.
   */
  readonly minWidth?: number;
  readonly kind?: 'text' | 'strong' | 'mono' | 'muted' | 'status' | 'priority' | 'number' | 'currency' | 'date';
  readonly alignment?: 'left' | 'right' | 'center';
  readonly allowSorting?: boolean;
}

/**
 * The list surface every register screen sits on.
 *
 * A wrapper, not a re-implementation: it configures `dx-data-grid` and adds the
 * cell vocabulary above. Everything a grid does that matters — sorting,
 * filtering, keyboard navigation, virtual scroll, export — stays DevExtreme's,
 * because those are exactly the things a hand-rolled table gets wrong quietly.
 *
 * `actions` takes a template rather than a list of buttons: what a row offers is
 * a decision about that row's state ("receive return" only when one was
 * requested), and the screen is the only thing that knows it.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'ams-entity-grid',
  imports: [
    CurrencyPipe,
    DatePipe,
    DxDataGridModule,
    DxTemplateModule,
    NgTemplateOutlet,
    PriorityDot,
    StatusChip,
  ],
  template: `
    <dx-data-grid
      #grid
      class="grid"
      [dataSource]="data()"
      [keyExpr]="keyExpr()"
      [showBorders]="false"
      [showColumnLines]="false"
      [rowAlternationEnabled]="false"
      [hoverStateEnabled]="true"
      [columnAutoWidth]="false"
      [allowColumnResizing]="true"
      columnResizingMode="widget"
      [wordWrapEnabled]="false"
      [noDataText]="noDataText()"
      [height]="height()"
      (onRowClick)="rowActivated.emit($event.data)"
      (onExporting)="exportToWorkbook($event)"
    >
      <dxo-data-grid-scrolling mode="virtual" />
      <dxo-data-grid-sorting mode="multiple" />
      @if (searchable()) {
        <dxo-data-grid-search-panel [visible]="true" [width]="240" placeholder="Search…" />
      }
      @if (allowExport()) {
        <dxo-data-grid-export [enabled]="true" [formats]="['xlsx']" />
      }

      @for (column of columns(); track column.dataField) {
        <dxi-data-grid-column
          [dataField]="column.dataField"
          [caption]="column.caption"
          [width]="column.width"
          [minWidth]="column.width ? undefined : (column.minWidth ?? 110)"
          [alignment]="column.alignment ?? 'left'"
          [allowSorting]="column.allowSorting ?? true"
          [cellTemplate]="'ams-' + (column.kind ?? 'text')"
        />
      }

      @if (actions()) {
        <dxi-data-grid-column
          caption=""
          [width]="actionsWidth()"
          alignment="right"
          [allowSorting]="false"
          [allowFiltering]="false"
          cellTemplate="ams-actions"
        />
      }

      <!--
        The host's action template, rendered through a named DevExtreme template
        rather than handed to cellTemplate directly.

        A bare TemplateRef is accepted by the binding and then silently renders
        nothing — the column appears, the cells are empty, and the buttons a row
        was supposed to offer are simply absent. Routing it through
        ngTemplateOutlet inside a template DevExtreme owns is what makes the
        row's own context reach the host's markup.
      -->
      <div *dxTemplate="let cell of 'ams-actions'" class="cell cell--actions">
        <ng-container *ngTemplateOutlet="actions()!; context: { $implicit: cell }" />
      </div>

      <div *dxTemplate="let cell of 'ams-text'" class="cell">{{ cell.value }}</div>
      <div *dxTemplate="let cell of 'ams-strong'" class="cell cell--strong">{{ cell.value }}</div>
      <div *dxTemplate="let cell of 'ams-mono'" class="cell ams-mono cell--mono">{{ cell.value }}</div>
      <div *dxTemplate="let cell of 'ams-muted'" class="cell cell--muted">{{ cell.value }}</div>
      <div *dxTemplate="let cell of 'ams-number'" class="cell ams-mono cell--number">{{ cell.value }}</div>
      <div *dxTemplate="let cell of 'ams-currency'" class="cell ams-mono cell--number">
        {{ cell.value | currency: 'INR' : 'symbol-narrow' : '1.0-0' }}
      </div>
      <div *dxTemplate="let cell of 'ams-date'" class="cell ams-mono cell--mono">
        {{ cell.value | date: 'd MMM yyyy' }}
      </div>
      <div *dxTemplate="let cell of 'ams-status'" class="cell">
        <ams-status-chip [status]="cell.value ?? ''" [dot]="true" [bare]="true" />
      </div>
      <div *dxTemplate="let cell of 'ams-priority'" class="cell">
        <ams-priority-dot [priority]="cell.value ?? ''" />
      </div>
    </dx-data-grid>
  `,
  styles: `
    :host {
      display: block;
      background: var(--ams-surface);
      border: 0.0625rem solid var(--ams-line);
      border-radius: var(--ams-radius);
      overflow: hidden;
    }

    .cell {
      font-size: 0.78125rem;
      color: var(--ams-ink-dim);
    }

    .cell--strong {
      font-weight: 600;
      color: var(--ams-ink);
    }

    .cell--mono {
      font-size: 0.6875rem;
      font-weight: 600;
    }

    .cell--number {
      font-size: 0.71875rem;
      font-weight: 600;
      color: var(--ams-ink);
    }

    .cell--muted {
      color: var(--ams-muted);
    }

    .cell--actions {
      display: flex;
      justify-content: flex-end;
      gap: 0.375rem;
      flex-wrap: wrap;
    }

    ::ng-deep .grid .dx-datagrid-headers {
      background: var(--ams-surface-alt);
      letter-spacing: 0.07em;
      text-transform: uppercase;
      color: var(--ams-muted);
    }

    /*
     * The heading text, not the row that holds it.
     *
     * Setting these on .dx-datagrid-headers did nothing: DevExtreme styles the
     * inner text element directly and wins on specificity, so headings had been
     * rendering at 14px and weight 500 while this file asked for 10px and 700.
     * Only the letter-spacing and the upper-casing got through, because those
     * inherit — which is why they read as large, thin and spaced rather than as
     * the small heavy label everywhere else uses.
     */
    ::ng-deep .grid .dx-datagrid-headers .dx-datagrid-text-content {
      font-size: 0.6875rem;
      font-weight: 700;
    }

    /*
     * The strip above the headings that holds the export button.
     *
     * DevExtreme gives its toolbar a fixed 56px height regardless of what is in
     * it, so a single 36px icon button was reserving a 57px band of empty white
     * across the full width of every grid — read as a rendering fault on the
     * screens where export is the only tool.
     *
     * Sized to the button it holds instead. An explicit height rather than
     * auto: the toolbar positions its sections absolutely, so a collapsed
     * container leaves the button hanging outside the strip it belongs to.
     */
    ::ng-deep .grid .dx-datagrid-header-panel {
      padding: var(--ams-space-1) var(--ams-space-3);
      border-bottom: 0.0625rem solid var(--ams-line);
    }

    ::ng-deep .grid .dx-datagrid-header-panel .dx-toolbar,
    ::ng-deep .grid .dx-datagrid-header-panel .dx-toolbar-items-container {
      height: 2.25rem;
      min-height: 0;
      padding: 0;
    }
  `,
})
export class EntityGrid<TRow> {
  private readonly grid = viewChild<DxDataGridComponent>('grid');

  readonly data = input.required<readonly TRow[]>();

  readonly columns = input.required<readonly AmsGridColumn[]>();

  readonly keyExpr = input('id');

  readonly searchable = input(false);

  readonly allowExport = input(false);

  readonly exportName = input('ams-export');

  readonly height = input<number | string | undefined>(undefined);

  readonly noDataText = input('Nothing here yet.');

  /** Trailing per-row action column. `let-cell` gives the DevExtreme cell info. */
  readonly actions = input<TemplateRef<unknown> | null>(null);

  readonly actionsWidth = input<number>(150);

  readonly rowActivated = output<TRow>();

  /**
   * The export, done properly.
   *
   * DevExtreme's `export.enabled` only puts the button on the toolbar — without
   * an `onExporting` handler it warns (W1024) and silently produces nothing,
   * which is the worst possible outcome: a control the user presses that appears
   * to do its job. The workbook is built from the grid's *current* state, so
   * whatever filtering and sorting is on screen is what lands in the file.
   *
   * ExcelJS and the write are imported lazily: they are roughly half a megabyte
   * that most sessions never need, and paying for them on first paint of every
   * list screen would be a real cost for an occasional action.
   */
  protected async exportToWorkbook(event: ExportingEvent): Promise<void> {
    const [{ Workbook }, { exportDataGrid }, { saveAs }] = await Promise.all([
      import('exceljs'),
      import('devextreme/excel_exporter'),
      import('file-saver'),
    ]);

    const workbook = new Workbook();
    const worksheet = workbook.addWorksheet('Export');

    await exportDataGrid({
      component: this.grid()?.instance,
      worksheet,
      autoFilterEnabled: true,
    });

    const buffer = await workbook.xlsx.writeBuffer();

    saveAs(
      new Blob([buffer], { type: 'application/octet-stream' }),
      `${event.fileName ?? this.exportName()}.xlsx`,
    );

    // DevExtreme's own exporter would otherwise run after this one and produce a
    // second, plainer file for the same click.
    event.cancel = true;
  }
}
