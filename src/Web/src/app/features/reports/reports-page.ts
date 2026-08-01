import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { DxChartModule, DxNumberBoxModule, DxTabsModule } from 'devextreme-angular';
import { Observable } from 'rxjs';

import { ReportsApi } from '../../core/api/api.contracts';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { AmsGridColumn, EntityGrid } from '../../shared/ui/entity-grid';
import { PageHeader } from '../../shared/ui/page-header';

/** A bar chart drawn from two of the report's own fields. */
interface ChartSpec {
  readonly argumentField: string;
  readonly valueField: string;
}

/** One report: what to call it, how to fetch it, and how to render its rows. */
interface ReportSpec {
  readonly key: string;
  readonly title: string;
  /** What the list is *for* — the action somebody takes after reading it. */
  readonly purpose: string;
  readonly keyExpr: string;
  readonly columns: readonly AmsGridColumn[];
  readonly chart?: ChartSpec;
  /** Whether the report takes the day-count control. */
  readonly takesDays?: 'idle' | 'expiry';
}

/**
 * The reports, each with its own columns.
 *
 * There is deliberately no generic "render whatever the server returned" path.
 * Every one of these has a different shape, and a grid that renders unlabelled
 * rows cannot right-align a currency, format a date, or tell somebody that
 * −1 remaining seats is the finding rather than an error. Nine specifications
 * is more code than one loop and it is the difference between a report and a
 * dump.
 */
const REPORTS: readonly ReportSpec[] = [
  {
    key: 'pv-pending',
    title: 'Verification outstanding',
    purpose: 'Assets the active cycle has not reached. Work it down to zero.',
    keyExpr: 'assetId',
    columns: [
      { dataField: 'assetNumber', caption: 'Asset', width: 150, kind: 'mono' },
      { dataField: 'assetName', caption: 'Name', minWidth: 180, kind: 'strong' },
      { dataField: 'locationName', caption: 'Branch', minWidth: 120 },
      { dataField: 'holderName', caption: 'Held by', minWidth: 140, kind: 'muted' },
      { dataField: 'lastVerifiedOnUtc', caption: 'Last verified', width: 155, kind: 'date' },
    ],
  },
  {
    key: 'pv-completion',
    title: 'Verification progress',
    purpose: 'How far each branch has got through the active cycle.',
    keyExpr: 'locationName',
    columns: [
      { dataField: 'locationName', caption: 'Branch', minWidth: 160, kind: 'strong' },
      { dataField: 'totalAssets', caption: 'Assets', width: 90, alignment: 'right', kind: 'number' },
      { dataField: 'verifiedAssets', caption: 'Verified', width: 90, alignment: 'right', kind: 'number' },
      { dataField: 'completionPercent', caption: 'Complete %', width: 110, alignment: 'right', kind: 'number' },
    ],
    chart: { argumentField: 'locationName', valueField: 'completionPercent' },
  },
  {
    key: 'active-allocations',
    title: 'Assets in hand',
    purpose: 'Everything currently held, overdue first.',
    keyExpr: 'allocationId',
    columns: [
      { dataField: 'assetNumber', caption: 'Asset', width: 150, kind: 'mono' },
      { dataField: 'employeeName', caption: 'Held by', minWidth: 160, kind: 'strong' },
      { dataField: 'locationName', caption: 'Branch', minWidth: 120 },
      { dataField: 'daysHeld', caption: 'Days held', width: 100, alignment: 'right', kind: 'number' },
      { dataField: 'expectedReturnDate', caption: 'Due back', width: 120, kind: 'date' },
      { dataField: 'isOverdue', caption: 'Overdue', width: 90, kind: 'status' },
    ],
  },
  {
    key: 'ageing',
    title: 'Ageing',
    purpose: 'How old the estate is, by band.',
    keyExpr: 'band',
    columns: [
      { dataField: 'band', caption: 'Age band', minWidth: 140, kind: 'strong' },
      { dataField: 'assetCount', caption: 'Assets', width: 90, alignment: 'right', kind: 'number' },
      { dataField: 'totalValue', caption: 'Value', width: 140, alignment: 'right', kind: 'currency' },
    ],
    chart: { argumentField: 'band', valueField: 'assetCount' },
  },
  {
    key: 'asset-value',
    title: 'Value by category',
    purpose: 'Purchase cost and average age, per category and branch.',
    keyExpr: 'categoryName',
    columns: [
      { dataField: 'categoryName', caption: 'Category', minWidth: 150, kind: 'strong' },
      { dataField: 'locationName', caption: 'Branch', minWidth: 130 },
      { dataField: 'assetCount', caption: 'Assets', width: 90, alignment: 'right', kind: 'number' },
      { dataField: 'totalPurchaseCost', caption: 'Purchase cost', width: 150, alignment: 'right', kind: 'currency' },
      { dataField: 'averageAgeYears', caption: 'Avg age (yrs)', width: 120, alignment: 'right', kind: 'number' },
    ],
  },
  {
    key: 'unmapped',
    title: 'Unassigned assets',
    purpose: 'Active assets with nobody holding them.',
    keyExpr: 'assetId',
    columns: [
      { dataField: 'assetNumber', caption: 'Asset', width: 150, kind: 'mono' },
      { dataField: 'assetName', caption: 'Name', minWidth: 200, kind: 'strong' },
      { dataField: 'locationName', caption: 'Branch', minWidth: 140 },
    ],
  },
  {
    key: 'idle-assets',
    title: 'Idle stock',
    purpose: 'In-stock assets nothing has happened to. Redeploy or scrap.',
    keyExpr: 'assetId',
    takesDays: 'idle',
    columns: [
      { dataField: 'assetNumber', caption: 'Asset', width: 150, kind: 'mono' },
      { dataField: 'assetName', caption: 'Name', minWidth: 180, kind: 'strong' },
      { dataField: 'locationName', caption: 'Branch', minWidth: 130 },
      { dataField: 'daysIdle', caption: 'Days idle', width: 100, alignment: 'right', kind: 'number' },
      { dataField: 'lastMovementOnUtc', caption: 'Last movement', width: 140, kind: 'date' },
    ],
  },
  {
    key: 'expiry-due',
    title: 'Expiring soon',
    purpose: 'Warranty, calibration and contract dates coming up.',
    keyExpr: 'reference',
    takesDays: 'expiry',
    columns: [
      { dataField: 'kind', caption: 'Kind', width: 120, kind: 'status' },
      { dataField: 'reference', caption: 'Reference', width: 160, kind: 'mono' },
      { dataField: 'description', caption: 'Description', minWidth: 200, kind: 'strong' },
      { dataField: 'dueDate', caption: 'Due', width: 120, kind: 'date' },
      { dataField: 'daysRemaining', caption: 'Days left', width: 100, alignment: 'right', kind: 'number' },
    ],
  },
  {
    key: 'stale-agents',
    title: 'Silent machines',
    purpose: 'Assets whose agent has stopped reporting.',
    keyExpr: 'assetId',
    columns: [
      { dataField: 'assetNumber', caption: 'Asset', width: 150, kind: 'mono' },
      { dataField: 'hostname', caption: 'Host', minWidth: 150, kind: 'strong' },
      { dataField: 'locationName', caption: 'Branch', minWidth: 130 },
      { dataField: 'loggedInUser', caption: 'Last user', minWidth: 130, kind: 'muted' },
      { dataField: 'lastSeenOnUtc', caption: 'Last seen', width: 140, kind: 'date' },
      { dataField: 'daysSilent', caption: 'Days', width: 80, alignment: 'right', kind: 'number' },
    ],
  },
  {
    key: 'health-alerts',
    title: 'Machines in trouble',
    purpose: 'Currently breaching a disk, memory or uptime threshold.',
    keyExpr: 'assetId',
    columns: [
      { dataField: 'assetNumber', caption: 'Asset', width: 150, kind: 'mono' },
      { dataField: 'hostname', caption: 'Host', minWidth: 150, kind: 'strong' },
      { dataField: 'locationName', caption: 'Branch', minWidth: 130 },
      { dataField: 'systemDrivePercent', caption: 'Disk %', width: 90, alignment: 'right', kind: 'number' },
      { dataField: 'memoryPercent', caption: 'Memory %', width: 100, alignment: 'right', kind: 'number' },
      { dataField: 'uptimeHours', caption: 'Uptime (h)', width: 110, alignment: 'right', kind: 'number' },
    ],
  },
  {
    key: 'software-compliance',
    title: 'Licence compliance',
    purpose: 'Installed seats against licensed seats. Negative means buy.',
    keyExpr: 'softwareName',
    columns: [
      { dataField: 'softwareName', caption: 'Title', minWidth: 200, kind: 'strong' },
      { dataField: 'publisher', caption: 'Publisher', minWidth: 150, kind: 'muted' },
      { dataField: 'licensedSeats', caption: 'Licensed', width: 100, alignment: 'right', kind: 'number' },
      { dataField: 'installedCount', caption: 'Installed', width: 100, alignment: 'right', kind: 'number' },
      { dataField: 'seatsRemaining', caption: 'Remaining', width: 110, alignment: 'right', kind: 'number' },
      { dataField: 'isUnlicensed', caption: 'Uncatalogued', width: 120, kind: 'status' },
    ],
  },
];

/**
 * The reporting views, read rather than recomputed.
 *
 * One report at a time behind a tab strip. Loading all eleven at once was the
 * obvious alternative and the wrong one: they are branch-scoped Dapper queries
 * over six schemas, and a screen that fires all of them on open costs a second
 * of database time to show ten reports nobody asked for.
 *
 * Charts appear only where a bar means something — a completion percentage per
 * branch, an ageing band. A list of machines does not become clearer for being
 * drawn as bars, and a chart of one row per asset is a picture of a table.
 *
 * No series is coloured with the brand red or given an explicit `palette`: both
 * are banned for data by SKILL.md §7, and a report is exactly where a borrowed
 * brand colour reads as "this is the important one".
 */
@Component({
  selector: 'ams-reports-page',
  imports: [DxChartModule, DxNumberBoxModule, DxTabsModule, EntityGrid, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './reports-page.html',
  styleUrl: './reports-page.scss',
})
export class ReportsPage {
  private readonly reports = inject(ReportsApi);
  private readonly refresh = inject(RefreshBus);

  protected readonly specs = REPORTS;

  /**
   * The tab strip's own items.
   *
   * Projected to `text` rather than bound with `displayExpr`, because `dx-tabs`
   * renders `item.text` and ignores the expression — which showed up as a row of
   * tabs with no words on them. The page still worked, in that clicking one
   * changed the report, but nothing said which report you were on or what any
   * of the others were.
   */
  protected readonly tabItems = REPORTS.map((report) => ({
    key: report.key,
    text: report.title,
  }));

  protected readonly selectedIndex = signal(0);

  /** Day windows the two parameterised reports take. */
  protected readonly idleDays = signal(90);
  protected readonly expiryDays = signal(60);

  protected readonly selected = computed(() => REPORTS[this.selectedIndex()]);

  private readonly rowsResource = rxResource({
    params: () => ({
      key: this.selected().key,
      idleDays: this.idleDays(),
      expiryDays: this.expiryDays(),
      version: this.refresh.version(),
    }),
    stream: ({ params }) => this.load(params.key, params.idleDays, params.expiryDays),
  });

  protected readonly rows = computed<readonly unknown[]>(() => this.rowsResource.value() ?? []);

  /** Spread copy: `dx-chart`'s `dataSource` input rejects a readonly array. */
  protected chartData(): unknown[] {
    return [...this.rows()];
  }

  protected onTabChange(index: number | null): void {
    if (index !== null) {
      this.selectedIndex.set(index);
    }
  }

  private load(key: string, idleDays: number, expiryDays: number): Observable<readonly unknown[]> {
    switch (key) {
      case 'pv-pending':
        return this.reports.pendingVerification();
      case 'pv-completion':
        return this.reports.verificationCompletion();
      case 'active-allocations':
        return this.reports.activeAllocations();
      case 'ageing':
        return this.reports.ageing();
      case 'asset-value':
        return this.reports.assetValue();
      case 'unmapped':
        return this.reports.unmapped();
      case 'idle-assets':
        return this.reports.idleAssets(idleDays);
      case 'expiry-due':
        return this.reports.expiryDue(expiryDays);
      case 'stale-agents':
        return this.reports.staleAgents();
      case 'health-alerts':
        return this.reports.healthAlerts();
      default:
        return this.reports.softwareCompliance();
    }
  }
}
