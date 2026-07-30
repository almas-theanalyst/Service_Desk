import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { DxChartModule } from 'devextreme-angular';

import { DashboardApi } from '../../core/api/api.contracts';
import type { ReportSeries, ReportSeriesPoint } from '../../core/api/models';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { AmsGridColumn, EntityGrid } from '../../shared/ui/entity-grid';
import { PageHeader } from '../../shared/ui/page-header';

const POINT_COLUMNS: readonly AmsGridColumn[] = [
  { dataField: 'label', caption: 'Label', kind: 'strong' },
  { dataField: 'value', caption: 'Count', width: 90, alignment: 'right', kind: 'number' },
];

/**
 * The reporting views, read rather than recomputed.
 *
 * The design's HTML mocked each report as a row of coloured `<span>` widths —
 * a bar chart drawn by hand, one div at a time. The design's handoff note on
 * this screen asks explicitly for real `dx-chart` series instead, which is
 * the difference between a picture of a bar chart and a chart a screen reader
 * announces values for and a user can hover for the exact number.
 *
 * Each card pairs the chart with a small `ams-entity-grid` of the same points
 * rather than a bare "Export" button wired to `exportDataGrid` on a grid that
 * is never shown: a control a user cannot see first is a control they do not
 * trust enough to press, and the paired grid lets someone confirm the numbers
 * behind the bars before pulling them into Excel — the grid's own `xlsx`
 * export is `ExcelJS` under the hood on the live client, so nothing here is
 * pretending to export more than the grid already can.
 *
 * No series is coloured with the brand red or given an explicit `palette` —
 * both are banned for data by SKILL.md §7, and a report is exactly where a
 * borrowed brand colour would be misread as "this is the important one".
 */
@Component({
  selector: 'ams-reports-page',
  imports: [DxChartModule, EntityGrid, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './reports-page.html',
  styleUrl: './reports-page.scss',
})
export class ReportsPage {
  private readonly dashboard = inject(DashboardApi);
  private readonly refresh = inject(RefreshBus);

  protected readonly pointColumns = POINT_COLUMNS;

  private readonly reportsResource = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.dashboard.reports(),
  });

  protected readonly series = computed<readonly ReportSeries[]>(
    () => this.reportsResource.value() ?? [],
  );

  /** Spread copy per series: `dx-chart`'s `dataSource` input rejects `readonly T[]`. */
  protected points(report: ReportSeries): ReportSeriesPoint[] {
    return [...report.points];
  }
}
