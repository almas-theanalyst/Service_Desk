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
    expect(component.searchable()).toBe(false);
    expect(component.actions()).toBeNull();
    expect(component.noDataText().length).toBeGreaterThan(0);
  });
});
