import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { DxButtonModule, DxTextBoxModule } from 'devextreme-angular';

import { OrganizationApi } from '../../core/api/api.contracts';
import { Capabilities } from '../../core/auth/capabilities';
import { SessionService } from '../../core/auth/session.service';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';
import { AmsGridColumn, EntityGrid } from '../../shared/ui/entity-grid';
import { PageHeader } from '../../shared/ui/page-header';
import { SegmentedFilter } from '../../shared/ui/segmented-filter';

import { MasterEditDialog, MasterKind, MasterRow } from './master-edit-dialog';

const TABS = ['Locations', 'Departments', 'Vendors', 'Employees'];

const LOCATION_COLUMNS: readonly AmsGridColumn[] = [
  { dataField: 'locationCode', caption: 'Code', width: 100, kind: 'mono' },
  { dataField: 'locationName', caption: 'Branch', kind: 'strong' },
  { dataField: 'officeLabel', caption: 'Type', width: 130, allowSorting: false },
  { dataField: 'assetCount', caption: 'Assets', width: 100, kind: 'number' },
];

const DEPARTMENT_COLUMNS: readonly AmsGridColumn[] = [
  { dataField: 'departmentName', caption: 'Department', kind: 'strong' },
  { dataField: 'statusName', caption: 'Status', width: 130, kind: 'status' },
];

const VENDOR_COLUMNS: readonly AmsGridColumn[] = [
  { dataField: 'vendorName', caption: 'Vendor', kind: 'strong' },
  { dataField: 'contactPerson', caption: 'Contact', width: 220 },
  { dataField: 'phone', caption: 'Phone', width: 160, kind: 'mono' },
];

const EMPLOYEE_COLUMNS: readonly AmsGridColumn[] = [
  { dataField: 'fullName', caption: 'Employee', kind: 'strong' },
  { dataField: 'employeeCode', caption: 'Code', width: 100, kind: 'mono' },
  { dataField: 'departmentName', caption: 'Department', width: 150 },
  { dataField: 'locationName', caption: 'Location', width: 150 },
  { dataField: 'reportingManagerName', caption: 'Manager', width: 150 },
  { dataField: 'heldAssetCount', caption: 'Assets', width: 90, kind: 'number' },
];

/**
 * The four master lists everything else in AMS points at.
 *
 * `<ams-segmented-filter>` rather than `dx-tab-panel`: the design draws these as
 * four pills sharing one row with the title, not as a bordered tab strip with its
 * own content chrome, and the pills are exactly what the shared filter already
 * is. Each tab is its own `rxResource` — switching tabs never re-fetches data the
 * user already has, and a slow vendor list does not block the locations grid.
 *
 * Locations and departments are the two masters an administrator grows over
 * time (a new branch opens, a department splits); vendors and employees are
 * populated from SAP and HR feeds respectively, so only the first two get an
 * inline "add" row here.
 */
@Component({
  selector: 'ams-org-master-page',
  imports: [
    DxButtonModule,
    DxTextBoxModule,
    EntityGrid,
    MasterEditDialog,
    PageHeader,
    SegmentedFilter,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './org-master-page.html',
  styleUrl: './org-master-page.scss',
})
export class OrgMasterPage {
  private readonly organization = inject(OrganizationApi);
  private readonly refresh = inject(RefreshBus);
  private readonly toast = inject(ToastService);
  private readonly session = inject(SessionService);

  protected readonly tabs = TABS;

  /** Plain `string`, not a literal union: the two-way bind to `SegmentedFilter`
   *  needs a `WritableSignal<string>` to match its `model.required<string>()`. */
  protected readonly tab = signal('Locations');

  protected readonly newName = signal('');

  protected readonly editOpen = signal(false);

  /**
   * The row being corrected, and which list it came from.
   *
   * Kept separate from `tab()` so closing the dialog does not clear the form
   * mid-animation when somebody switches tab behind it.
   */
  protected readonly editRow = signal<MasterRow>(null);

  protected readonly editKind = signal<MasterKind>('Locations');

  protected readonly busy = signal(false);

  protected readonly canEdit = computed(() => this.session.has(Capabilities.organizationEdit));

  protected readonly showAddRow = computed(
    () => this.canEdit() && (this.tab() === 'Locations' || this.tab() === 'Departments'),
  );

  protected readonly addPlaceholder = computed(() =>
    this.tab() === 'Locations' ? 'New branch name…' : 'New department name…',
  );

  private readonly locations = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.organization.locations(),
  });

  private readonly departments = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.organization.departments(),
  });

  private readonly vendors = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.organization.vendors(),
  });

  private readonly employees = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.organization.employees(),
  });

  protected readonly locationColumns = LOCATION_COLUMNS;
  protected readonly departmentColumns = DEPARTMENT_COLUMNS;
  protected readonly vendorColumns = VENDOR_COLUMNS;
  protected readonly employeeColumns = EMPLOYEE_COLUMNS;

  /** Adds the display-only fields the grid reads without changing the wire shape. */
  protected readonly locationRows = computed(() =>
    (this.locations.value() ?? []).map((location) => ({
      ...location,
      officeLabel: location.isHeadOffice ? 'Head office' : 'Branch',
    })),
  );

  protected readonly departmentRows = computed(() =>
    (this.departments.value() ?? []).map((department) => ({
      ...department,
      statusName: department.isActive ? 'Active' : 'Inactive',
    })),
  );

  protected readonly vendorRows = computed(() => this.vendors.value() ?? []);

  protected readonly employeeRows = computed(() => this.employees.value() ?? []);

  protected addLocation(): void {
    const name = this.newName().trim();

    if (!name) {
      return;
    }

    this.busy.set(true);

    // The code is what everything else joins on, so it cannot be derived
    // from a display name somebody may later correct.
    this.organization.addLocation(name.toUpperCase().replace(/\s+/g, '-'), name).subscribe({
      next: () => this.onAdded(name, 'Location'),
      error: (error: unknown) => this.onAddFailed(error),
    });
  }

  protected addDepartment(): void {
    const name = this.newName().trim();

    if (!name) {
      return;
    }

    this.busy.set(true);

    this.organization.addDepartment(name).subscribe({
      next: () => this.onAdded(name, 'Department'),
      error: (error: unknown) => this.onAddFailed(error),
    });
  }

  protected openEdit(row: MasterRow): void {
    this.editKind.set(this.tab() as MasterKind);
    this.editRow.set(row);
    this.editOpen.set(true);
  }

  protected onSaved(): void {
    this.editRow.set(null);
    this.locations.reload();
    this.vendors.reload();
    this.employees.reload();
  }

  /**
   * Deactivates an employee.
   *
   * Their allocations, acknowledgements and ticket history all point at this
   * row, so removing it would orphan every one of them. The server marks them
   * inactive; nothing is deleted.
   */
  protected deactivate(row: { id: number; fullName: string }): void {
    this.organization.deactivateEmployee(row.id).subscribe({
      next: () => {
        this.toast.success(`${row.fullName} deactivated. Their history is kept.`);
        this.employees.reload();
        this.refresh.bump();
      },
      error: (error: unknown) =>
        this.toast.failure(error, 'The employee could not be deactivated.'),
    });
  }

  protected toggleDepartment(departmentId: number): void {
    this.organization.toggleDepartment(departmentId).subscribe({
      next: () => {
        this.toast.success('Department status updated.');
        this.refresh.bump();
      },
      error: (error: unknown) =>
        this.toast.failure(error, 'The department status could not be changed.'),
    });
  }

  private onAdded(name: string, kind: string): void {
    this.busy.set(false);
    this.newName.set('');
    this.toast.success(`${kind} "${name}" added.`);
    this.refresh.bump();
  }

  private onAddFailed(error: unknown): void {
    this.busy.set(false);
    this.toast.failure(error, 'That could not be added.');
  }
}
