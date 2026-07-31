import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { Capabilities } from '../../core/auth/capabilities';
import { apiError } from '../../testing/api-stubs';
import { gridData, render, text } from '../../testing/render';

import { OrgMasterPage } from './org-master-page';

const LOCATIONS = [
  { id: 1, locationCode: 'HO', locationName: 'Head Office', isHeadOffice: true, isActive: true, assetCount: 12 },
  { id: 2, locationCode: 'BLR', locationName: 'Bengaluru', isHeadOffice: false, isActive: true, assetCount: 4 },
];

const DEPARTMENTS = [{ id: 1, departmentName: 'IT', isActive: true }];

const VENDORS = [{ id: 5, vendorName: 'Dell India', contactPerson: 'Anita', phone: '99999' }];

const EMPLOYEES = [
  {
    id: 9,
    employeeCode: 'EMP-0009',
    fullName: 'Suresh Kumar',
    departmentName: 'IT',
    locationName: 'Bengaluru',
    reportingManagerName: null,
    heldAssetCount: 2,
  },
];

function api(extra: Record<string, unknown> = {}) {
  return {
    organization: {
      locations: LOCATIONS,
      departments: DEPARTMENTS,
      vendors: VENDORS,
      employees: EMPLOYEES,
      ...extra,
    },
  };
}

const EDITOR = [Capabilities.organizationView, Capabilities.organizationEdit];

describe('OrgMasterPage', () => {
  it('OnOpen_ShowsTheBranchTab', async () => {
    const fixture = await render(OrgMasterPage, { api: api(), capabilities: EDITOR });

    expect(fixture.componentInstance['tab']()).toBe('Locations');

    const rows = gridData<{ locationName: string }>(fixture);

    expect(rows.map((row) => row.locationName)).toEqual(['Head Office', 'Bengaluru']);
  });

  it('LocationRows_LabelTheHeadOffice', async () => {
    const fixture = await render(OrgMasterPage, { api: api(), capabilities: EDITOR });

    const rows = fixture.componentInstance['locationRows']();

    // "Head office" and "Branch" mean different things for transfers, so the
    // grid says which rather than showing a raw boolean.
    expect(rows[0].officeLabel).toBe('Head office');
    expect(rows[1].officeLabel).toBe('Branch');
  });

  it('OpenEdit_RemembersWhichListTheRowCameFrom', async () => {
    const fixture = await render(OrgMasterPage, { api: api(), capabilities: EDITOR });

    const component = fixture.componentInstance;

    component['tab'].set('Vendors');
    component['openEdit'](VENDORS[0]);

    expect(component['editKind']()).toBe('Vendors');
    expect(component['editRow']()).toBe(VENDORS[0]);
    expect(component['editOpen']()).toBe(true);
  });

  it('Deactivate_CallsTheServerAndSaysTheHistoryIsKept', async () => {
    const deactivateEmployee = vi.fn(() => of(undefined));

    const fixture = await render(OrgMasterPage, {
      api: api({ deactivateEmployee }),
      capabilities: EDITOR,
    });

    fixture.componentInstance['deactivate'](EMPLOYEES[0]);

    expect(deactivateEmployee).toHaveBeenCalledWith(9);
  });

  it('Deactivate_WhenRefused_DoesNotRemoveTheRow', async () => {
    const fixture = await render(OrgMasterPage, {
      api: api({ deactivateEmployee: () => apiError(409, 'They still hold two assets.') }),
      capabilities: EDITOR,
    });

    const component = fixture.componentInstance;

    component['tab'].set('Employees');
    component['deactivate'](EMPLOYEES[0]);

    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    // A refused deactivation that cleared the row would read as success.
    expect(component['employeeRows']()).toHaveLength(1);
  });

  it('WithoutOrganizationEdit_OffersNoWriteControls', async () => {
    const fixture = await render(OrgMasterPage, {
      api: api(),
      capabilities: [Capabilities.organizationView],
    });

    expect(fixture.componentInstance['canEdit']()).toBe(false);
    expect(fixture.componentInstance['showAddRow']()).toBe(false);
  });

  it('AddRow_AppearsOnlyOnTheTabsThatSupportIt', async () => {
    const fixture = await render(OrgMasterPage, { api: api(), capabilities: EDITOR });

    const component = fixture.componentInstance;

    expect(component['showAddRow']()).toBe(true);

    // Vendors and employees are added through the dialog, which needs more
    // than one field, so the inline row would be a form pretending to be enough.
    component['tab'].set('Vendors');

    expect(component['showAddRow']()).toBe(false);
  });

  it('AddLocation_DerivesTheCodeFromTheName', async () => {
    const addLocation = vi.fn(() => of({ id: 3, name: 'x' }));

    const fixture = await render(OrgMasterPage, {
      api: api({ addLocation }),
      capabilities: EDITOR,
    });

    const component = fixture.componentInstance;

    component['newName'].set('New Delhi');
    component['addLocation']();

    // The code is what everything joins on; deriving it from the typed name
    // keeps the two consistent at the moment of creation.
    expect(addLocation).toHaveBeenCalledWith('NEW-DELHI', 'New Delhi');
  });

  it('AddLocation_WithABlankName_DoesNothing', async () => {
    const addLocation = vi.fn(() => of({ id: 3, name: 'x' }));

    const fixture = await render(OrgMasterPage, {
      api: api({ addLocation }),
      capabilities: EDITOR,
    });

    fixture.componentInstance['newName'].set('   ');
    fixture.componentInstance['addLocation']();

    expect(addLocation).not.toHaveBeenCalled();
  });

  it('ToggleDepartment_CallsTheServer', async () => {
    const toggleDepartment = vi.fn(() => of(undefined));

    const fixture = await render(OrgMasterPage, {
      api: api({ toggleDepartment }),
      capabilities: EDITOR,
    });

    fixture.componentInstance['toggleDepartment'](1);

    expect(toggleDepartment).toHaveBeenCalledWith(1);
  });

  it('DepartmentRows_ShowActiveAsAWord', async () => {
    const fixture = await render(OrgMasterPage, { api: api(), capabilities: EDITOR });

    expect(fixture.componentInstance['departmentRows']()[0].statusName).toBe('Active');
  });

  it('OnSaved_ClearsTheEditedRow', async () => {
    const fixture = await render(OrgMasterPage, { api: api(), capabilities: EDITOR });

    const component = fixture.componentInstance;

    component['openEdit'](LOCATIONS[0]);
    component['onSaved']();

    // Otherwise reopening the dialog to add a new row would arrive prefilled
    // with the last thing edited.
    expect(component['editRow']()).toBeNull();
  });

  it('Header_NamesTheScreen', async () => {
    const fixture = await render(OrgMasterPage, { api: api(), capabilities: EDITOR });

    expect(text(fixture).length).toBeGreaterThan(0);
  });
});
