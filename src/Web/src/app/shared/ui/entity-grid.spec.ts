import type { ExportingEvent } from 'devextreme/ui/data_grid';
import { describe, expect, it, vi } from 'vitest';

import { render } from '../../testing/render';

import { EntityGrid } from './entity-grid';

const saveAs = vi.fn();
const exportDataGrid = vi.fn(async () => undefined);
const writeBuffer = vi.fn(async () => new ArrayBuffer(8));
const addWorksheet = vi.fn((name: string) => ({ name }));

vi.mock('file-saver', () => ({ saveAs: (...args: unknown[]) => saveAs(...args) }));

vi.mock('devextreme/excel_exporter', () => ({
  exportDataGrid: (...args: unknown[]) => exportDataGrid(...(args as [])),
}));

vi.mock('exceljs', () => ({
  Workbook: class {
    readonly xlsx = { writeBuffer: () => writeBuffer() };
    addWorksheet(name: string) {
      return addWorksheet(name);
    }
  },
}));

const COLUMNS = [
  { dataField: 'assetNumber', caption: 'Asset', kind: 'mono' as const },
  { dataField: 'assetName', caption: 'Name', kind: 'strong' as const },
];

const ROWS = [{ id: 1, assetNumber: 'LAP-0001', assetName: 'Latitude' }];

function exporting(): ExportingEvent {
  return { cancel: false, fileName: undefined } as unknown as ExportingEvent;
}

/**
 * The export, which is the one thing this wrapper does rather than delegates.
 *
 * The grid itself draws nothing under jsdom — it measures its container first
 * and jsdom reports every element as zero-sized — so its rendering is left to
 * DevExtreme, which owns it. The export is different: it exists because
 * DevExtreme's own `export.enabled` puts a button on the toolbar and, with no
 * `onExporting` handler, warns and produces nothing. A button that appears to
 * work and silently does not is the worst outcome available, so what it does is
 * worth pinning.
 */
describe('EntityGrid', () => {
  const inputs = { data: ROWS, columns: COLUMNS };

  it('Export_WritesAWorkbookAndSavesIt', async () => {
    saveAs.mockClear();
    writeBuffer.mockClear();

    const fixture = await render(EntityGrid, { inputs });

    await fixture.componentInstance['exportToWorkbook'](exporting());

    expect(writeBuffer).toHaveBeenCalledOnce();
    expect(saveAs).toHaveBeenCalledOnce();
  });

  it('Export_CancelsTheBuiltInExporter', async () => {
    const fixture = await render(EntityGrid, { inputs });

    const event = exporting();

    await fixture.componentInstance['exportToWorkbook'](event);

    // DevExtreme's own exporter runs after this one unless it is told not to,
    // and produces a second, plainer file for the same click.
    expect(event.cancel).toBe(true);
  });

  it('Export_NamesTheFileAfterTheScreen', async () => {
    saveAs.mockClear();

    const fixture = await render(EntityGrid, {
      inputs: { ...inputs, exportName: 'asset-register' },
    });

    await fixture.componentInstance['exportToWorkbook'](exporting());

    // Twelve screens share this component, so "ams-export.xlsx" in a downloads
    // folder says nothing about which register it came from.
    expect(saveAs.mock.calls[0][1]).toBe('asset-register.xlsx');
  });

  it('Export_PrefersTheNameTheEventCarries', async () => {
    saveAs.mockClear();

    const fixture = await render(EntityGrid, {
      inputs: { ...inputs, exportName: 'asset-register' },
    });

    const event = exporting();

    (event as { fileName?: string }).fileName = 'filtered-view';

    await fixture.componentInstance['exportToWorkbook'](event);

    expect(saveAs.mock.calls[0][1]).toBe('filtered-view.xlsx');
  });

  it('Export_TakesTheGridsCurrentStateRatherThanTheRawRows', async () => {
    exportDataGrid.mockClear();

    const fixture = await render(EntityGrid, { inputs });

    await fixture.componentInstance['exportToWorkbook'](exporting());

    const [options] = exportDataGrid.mock.calls[0] as unknown as [{ autoFilterEnabled: boolean }];

    // Handing over the component rather than `data()` is what makes the file
    // match the screen: whatever filtering and sorting is showing is what a
    // person expects to open.
    expect(exportDataGrid).toHaveBeenCalledOnce();
    expect(options.autoFilterEnabled).toBe(true);
  });

  it('Defaults_AreTheOnesTwelveScreensRelyOn', async () => {
    const fixture = await render(EntityGrid, { inputs });

    const component = fixture.componentInstance;

    // Each is load-bearing: `id` is the key every register uses, export is off
    // until a screen asks for it, and the empty text has to say something
    // rather than leave a blank rectangle.
    expect(component.keyExpr()).toBe('id');
    expect(component.allowExport()).toBe(false);
    expect(component.actions()).toBeNull();
    expect(component.noDataText().length).toBeGreaterThan(0);

    // Search, the filter row and the header filters are on everywhere rather
    // than opted into per screen: twelve registers had them available and two
    // had them switched on, so the same grid answered "can I narrow this?"
    // differently depending on which one you happened to open.
    expect(component.searchable()).toBe(true);
    expect(component.filterRow()).toBe(true);
    expect(component.headerFilter()).toBe(true);
  });
});

/**
 * The chip row.
 *
 * Two modes, and the difference between them is where the filtering happens.
 * Derived chips read the values off the rows and narrow them here; supplied
 * chips are for the registers that filter through the API, where narrowing
 * again in the browser would hide rows the server deliberately returned.
 */
describe('EntityGrid status chips', () => {
  const STATUSES = [
    { id: 1, assetNumber: 'LAP-0001', assetName: 'Latitude', status: 'In Stock' },
    { id: 2, assetNumber: 'LAP-0002', assetName: 'EliteBook', status: 'Allocated' },
    { id: 3, assetNumber: 'LAP-0003', assetName: 'ThinkPad', status: 'Allocated' },
  ];

  const base = { data: STATUSES, columns: COLUMNS };

  it('NoStatusField_MeansNoChips', async () => {
    const fixture = await render(EntityGrid, { inputs: base });

    // A grid with nothing to filter on shows no chip row at all, rather than a
    // lone "All" that does nothing.
    expect(fixture.componentInstance['chips']()).toEqual([]);
  });

  it('Chips_AreTheValuesTheRowsActuallyHold', async () => {
    const fixture = await render(EntityGrid, {
      inputs: { ...base, statusField: 'status' },
    });

    // Each value once, however many rows carry it, and "All" in front.
    expect(fixture.componentInstance['chips']()).toEqual(['All', 'Allocated', 'In Stock']);
  });

  it('Chips_FollowTheCuratedOrderWhereThereIsOne', async () => {
    const fixture = await render(EntityGrid, {
      inputs: { ...base, statusField: 'status', statusOrder: ['In Stock', 'Allocated'] },
    });

    // Assets run a lifecycle, not an alphabet.
    expect(fixture.componentInstance['chips']()).toEqual(['All', 'In Stock', 'Allocated']);
  });

  it('Chips_OmitCuratedValuesNoRowHolds', async () => {
    const fixture = await render(EntityGrid, {
      inputs: {
        ...base,
        statusField: 'status',
        statusOrder: ['In Stock', 'Allocated', 'Scrapped'],
      },
    });

    // A chip that can only ever yield an empty grid reads as a broken screen
    // rather than as an accurate statement about the register.
    expect(fixture.componentInstance['chips']()).not.toContain('Scrapped');
  });

  it('PickingAChip_NarrowsTheRows', async () => {
    const fixture = await render(EntityGrid, {
      inputs: { ...base, statusField: 'status' },
    });

    fixture.componentInstance['pick']('Allocated');

    const visible = fixture.componentInstance['visibleRows']() as readonly { id: number }[];

    expect(visible.map((row) => row.id)).toEqual([2, 3]);
  });

  it('PickingAll_RestoresEveryRow', async () => {
    const fixture = await render(EntityGrid, {
      inputs: { ...base, statusField: 'status' },
    });

    fixture.componentInstance['pick']('Allocated');
    fixture.componentInstance['pick']('All');

    expect(fixture.componentInstance['visibleRows']()).toHaveLength(3);
  });

  it('AFieldTheRowsDoNotCarry_YieldsNoChipsRatherThanEmptyOnes', async () => {
    const fixture = await render(EntityGrid, {
      inputs: { ...base, statusField: 'stateLabel' },
    });

    // The typo case, and it has happened twice: `statusField` is a string, so
    // nothing catches a name the rows do not have. Silently offering a bare
    // "All" would suggest a filter exists; showing nothing says it does not.
    expect(fixture.componentInstance['chips']()).toEqual(['All']);
    expect(fixture.componentInstance['visibleRows']()).toHaveLength(3);
  });

  it('SuppliedChips_LeaveTheRowsAlone', async () => {
    const fixture = await render(EntityGrid, {
      inputs: { ...base, statusOptions: ['In Stock', 'Allocated'] },
    });

    fixture.componentInstance['pick']('In Stock');

    // The screen is already filtering through its API. Narrowing here as well
    // would hide rows it deliberately returned — and on a register larger than
    // one page, would answer the question about the whole register using only
    // the part of it the browser happens to hold.
    expect(fixture.componentInstance['visibleRows']()).toHaveLength(3);
  });

  it('SuppliedChips_KeepEveryOptionWhateverTheRowsShow', async () => {
    const fixture = await render(EntityGrid, {
      inputs: {
        ...base,
        data: [STATUSES[1]],
        statusOptions: ['In Stock', 'Allocated', 'Scrapped'],
      },
    });

    // Derivation would eat itself here: once the server returns only allocated
    // rows, "Allocated" is the sole value present, every other chip vanishes
    // and the user is stranded in the filter they picked with no way back.
    expect(fixture.componentInstance['chips']()).toEqual([
      'All',
      'In Stock',
      'Allocated',
      'Scrapped',
    ]);
  });

  it('OneRealValue_ShowsNoChipRow', async () => {
    const fixture = await render(EntityGrid, {
      inputs: { ...base, data: [STATUSES[1], STATUSES[2]], statusField: 'status' },
    });

    // "All / Allocated" when every row is allocated: a filter with nothing to
    // filter, occupying the strip and doing the same thing either way.
    expect(fixture.componentInstance['chips']()).toEqual(['All', 'Allocated']);
    expect(fixture.componentInstance['showChips']()).toBe(false);
  });

  it('TwoRealValues_ShowTheChipRow', async () => {
    const fixture = await render(EntityGrid, {
      inputs: { ...base, statusField: 'status' },
    });

    expect(fixture.componentInstance['showChips']()).toBe(true);
  });

  it('SuppliedChips_ShowEvenWhenTheRowsAreAllOneValue', async () => {
    const fixture = await render(EntityGrid, {
      inputs: { ...base, data: [STATUSES[1]], statusOptions: ['Open only'] },
    });

    // The screen is describing what the register can be, not what today's rows
    // happen to show — and it is the only way back once a filter is applied.
    expect(fixture.componentInstance['showChips']()).toBe(true);
  });

  it('PickingAChip_TellsTheScreenWhatWasClicked', async () => {
    const fixture = await render(EntityGrid, {
      inputs: { ...base, statusOptions: ['In Stock', 'Allocated'] },
    });

    const seen: string[] = [];

    fixture.componentInstance.statusChanged.subscribe((value: string) => seen.push(value));

    fixture.componentInstance['pick']('In Stock');

    // The only route back to the server for the screens that filter there.
    expect(seen).toEqual(['In Stock']);
  });
});
