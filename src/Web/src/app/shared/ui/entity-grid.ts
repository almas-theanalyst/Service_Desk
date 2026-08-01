import { CurrencyPipe, DatePipe, NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { DxDataGridComponent, DxDataGridModule } from 'devextreme-angular';
import type { ExportingEvent } from 'devextreme/ui/data_grid';
import { DxTemplateModule } from 'devextreme-angular/core';

import { PriorityDot } from './priority-dot';
import { SegmentedFilter } from './segmented-filter';
import { StatusChip } from './status-chip';

/** The chip that means "do not filter". Not a status any row can hold. */
const ALL = 'All';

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
    SegmentedFilter,
    StatusChip,
  ],
  template: `
    <dx-data-grid
      #grid
      class="grid"
      [dataSource]="visibleRows()"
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
      <dxo-data-grid-filter-row [visible]="filterRow()" />
      <dxo-data-grid-header-filter [visible]="headerFilter()" />
      <dxo-data-grid-column-chooser [enabled]="columnChooser()" mode="select" />
      @if (searchable()) {
        <dxo-data-grid-search-panel [visible]="true" [width]="220" placeholder="Search…" />
      }
      @if (allowExport()) {
        <dxo-data-grid-export [enabled]="true" [formats]="['xlsx']" />
      }

      <!--
        The toolbar, declared rather than defaulted.

        Naming it means the chips share the strip DevExtreme was already
        reserving for the export button instead of adding a second band of
        chrome above it. Listing an item is also the only way to keep it: an
        explicit toolbar replaces the default set, so anything omitted here
        disappears even though its feature is still switched on.
      -->
      <dxo-data-grid-toolbar>
        @if (showChips()) {
          <dxi-data-grid-item location="before" template="ams-chips" />
        }
        <dxi-data-grid-item name="searchPanel" location="after" />
        <dxi-data-grid-item name="columnChooserButton" location="after" />
        <dxi-data-grid-item name="exportButton" location="after" />
      </dxo-data-grid-toolbar>

      <div *dxTemplate="let _ of 'ams-chips'">
        <ams-segmented-filter [options]="chips()" [value]="status()" (valueChange)="pick($event)" />
      </div>

      @for (column of columns(); track column.dataField) {
        <dxi-data-grid-column
          [dataField]="column.dataField"
          [caption]="column.caption"
          [width]="column.width"
          [minWidth]="column.width ? undefined : (column.minWidth ?? 110)"
          [alignment]="column.alignment ?? 'left'"
          [allowSorting]="column.allowSorting ?? true"
          [editorOptions]="filterEditor"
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
     * Sized to the chip row it holds instead. An explicit height rather than
     * auto: the toolbar positions its sections absolutely, so a collapsed
     * container leaves its contents hanging outside the strip they belong to.
     */
    ::ng-deep .grid .dx-datagrid-header-panel {
      padding: var(--ams-space-1) var(--ams-space-3);
      border-bottom: 0.0625rem solid var(--ams-line);
    }

    /*
     * The filter row, made to look like something you can type in.
     *
     * DevExtreme renders these editors borderless, so the row arrives as a line
     * of magnifier glyphs floating on the background with no visible field
     * around them. It reads as decoration rather than as input, and a filter
     * nobody recognises as a filter is a filter nobody uses.
     */
    ::ng-deep .grid .dx-datagrid-filter-row {
      background: var(--ams-surface);
    }

    /*
     * Six classes deliberately. DevExtreme zeroes the border from
     * .dx-datagrid-content .dx-datagrid-table .dx-row .dx-editor-cell
     * .dx-texteditor — five classes — so five here only ties, and a tie goes to
     * whichever sheet loads last, which is theirs. The failure is quiet and
     * confusing: the background and the corner radius land because nothing else
     * claims them, and only the border silently does not.
     */
    ::ng-deep
      .grid
      .dx-datagrid-content
      .dx-datagrid-table
      .dx-datagrid-filter-row
      .dx-editor-cell
      .dx-texteditor {
      border: 0.0625rem solid var(--ams-line);
      border-radius: var(--ams-radius-sm);
      background: var(--ams-surface);
    }

    ::ng-deep
      .grid
      .dx-datagrid-content
      .dx-datagrid-table
      .dx-datagrid-filter-row
      .dx-editor-cell
      .dx-texteditor.dx-state-focused {
      border-color: var(--ams-brand);
    }

    ::ng-deep .grid .dx-datagrid-filter-row .dx-editor-cell .dx-texteditor-input {
      font-size: 0.75rem;
      min-height: 1.875rem;
      padding: 0 var(--ams-space-2);
    }

    ::ng-deep .grid .dx-datagrid-header-panel .dx-toolbar,
    ::ng-deep .grid .dx-datagrid-header-panel .dx-toolbar-items-container {
      height: 2.625rem;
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

  readonly searchable = input(true);

  readonly filterRow = input(true);

  readonly headerFilter = input(true);

  readonly columnChooser = input(true);

  readonly allowExport = input(false);

  /**
   * The field the chip row filters on — `status`, `stateLabel`, whichever this
   * screen calls it. Unset means no chip row.
   *
   * A field name rather than a list of chips because the list is a fact about
   * the data, not a decision the screen gets to make: hard-coding it means a
   * status added in the back end silently has no chip, and the rows carrying it
   * are then unreachable from the filter that claims to cover every value.
   */
  readonly statusField = input<string | null>(null);

  /**
   * Curated chip order, for the screens where the values have a sequence.
   *
   * Assets run In Stock → Allocated → Under Repair → Scrapped, which is a
   * lifecycle; alphabetical would interleave them meaninglessly. Only affects
   * order — a value present in the data but missing here still gets a chip,
   * because the alternative is rows nothing can filter to.
   */
  readonly statusOrder = input<readonly string[]>([]);

  /**
   * Chips the screen supplies itself, for the registers that filter on the
   * server.
   *
   * Assets narrows through the API because the browser only ever holds a page
   * of a real register: filtering those rows client-side answers "Allocated"
   * with the allocated rows *of the first five hundred*, which is a wrong
   * answer wearing the shape of a right one.
   *
   * Deriving the chips there would also eat itself — once the server returns
   * only allocated rows, "allocated" is the sole value present and every other
   * chip disappears, stranding the user in the filter they picked. So an
   * explicit list means: show these, filter nothing, tell me what was clicked.
   */
  readonly statusOptions = input<readonly string[] | null>(null);

  readonly exportName = input('ams-export');

  readonly height = input<number | string | undefined>(undefined);

  readonly noDataText = input('Nothing here yet.');

  /** Trailing per-row action column. `let-cell` gives the DevExtreme cell info. */
  readonly actions = input<TemplateRef<unknown> | null>(null);

  readonly actionsWidth = input<number>(150);

  readonly rowActivated = output<TRow>();

  /** The chip the user picked. `ALL` when the filter is off. */
  readonly statusChanged = output<string>();

  protected readonly status = signal(ALL);

  /**
   * The filter row's editors, outlined rather than filled.
   *
   * The theme's filled variant draws no border and tints nothing, so a filter
   * row arrives as a line of magnifier glyphs on the page background with no
   * field visible around them — input that does not look like input. Set here
   * rather than in CSS because the theme's own rules win, and rather than
   * globally because this is a statement about grids, not about every editor in
   * the app.
   *
   * A field, not an inline literal: a fresh object each cycle makes DevExtreme
   * tear the editors down and rebuild them, which drops whatever is half-typed.
   */
  protected readonly filterEditor = { stylingMode: 'outlined' } as const;

  /**
   * The chips, read off the rows rather than declared.
   *
   * Values the data does not contain get no chip: a filter offering a state
   * that always yields an empty grid reads as a broken screen rather than as an
   * accurate statement about the register.
   */
  protected readonly chips = computed<readonly string[]>(() => {
    const supplied = this.statusOptions();

    if (supplied) {
      return supplied.includes(ALL) ? supplied : [ALL, ...supplied];
    }

    const field = this.statusField();

    if (!field) {
      return [];
    }

    const present = new Set<string>();

    for (const row of this.data()) {
      const value = (row as Record<string, unknown>)[field];

      if (typeof value === 'string' && value.trim()) {
        present.add(value);
      }
    }

    const curated = this.statusOrder().filter((value) => present.has(value));
    const rest = [...present].filter((value) => !curated.includes(value)).sort();

    return [ALL, ...curated, ...rest];
  });

  /**
   * Whether the chip row is worth showing.
   *
   * Derived chips need two real values behind them. Every account being active
   * yields "All / Active", which is a filter with nothing to filter — it takes
   * up the strip, invites a click, and does the same thing whichever chip is
   * pressed. A screen that supplies its own list is exempt: it is describing
   * states the register can be in, not the ones today's rows happen to show.
   */
  protected readonly showChips = computed(() =>
    this.statusOptions() ? this.chips().length > 1 : this.chips().length > 2,
  );

  /**
   * The chip filter, applied to the data rather than to the grid.
   *
   * `filterValue` is the grid's *combined* filter — writing to it would wipe
   * whatever the user typed into the filter row. Narrowing the source instead
   * leaves the row filter, the header filters and the search box composing on
   * top of the chip, which is the behaviour the three of them together imply.
   */
  protected readonly visibleRows = computed<readonly TRow[]>(() => {
    const field = this.statusField();
    const chosen = this.status();

    // Supplied chips mean the screen is already filtering; narrowing here as
    // well would hide rows it deliberately returned.
    if (this.statusOptions() || !field || chosen === ALL || !this.chips().includes(chosen)) {
      return this.data();
    }

    return this.data().filter((row) => (row as Record<string, unknown>)[field] === chosen);
  });

  protected pick(value: string): void {
    this.status.set(value);
    this.statusChanged.emit(value);
  }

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
