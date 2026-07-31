import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { apiError } from '../../testing/api-stubs';
import { dialogText, open, render } from '../../testing/render';

import { MasterEditDialog } from './master-edit-dialog';

const LOCATION = {
  id: 3,
  locationCode: 'BLR',
  locationName: 'Bengaluru',
  isHeadOffice: false,
  isActive: true,
  assetCount: 4,
};

const VENDOR = { id: 5, vendorName: 'Dell India', contactPerson: 'Anita', phone: '99999' };

const EMPLOYEE = {
  id: 9,
  employeeCode: 'EMP-0009',
  fullName: 'Suresh Kumar',
  departmentName: 'IT',
  locationName: 'Bengaluru',
  reportingManagerName: null,
  heldAssetCount: 2,
};

function api(extra: Record<string, unknown> = {}) {
  return { organization: { locations: [LOCATION], ...extra } };
}

describe('MasterEditDialog', () => {
  it('WithNoRow_IsInAddMode', async () => {
    const fixture = await render(MasterEditDialog, {
      api: api(),
      inputs: { kind: 'Vendors' },
    });

    expect(fixture.componentInstance['editing']()).toBe(false);
    expect(fixture.componentInstance['title']()).toBe('New vendor');
  });

  it('WithARow_PrefillsAndSaysItIsAnEdit', async () => {
    const fixture = await render(MasterEditDialog, {
      api: api(),
      inputs: { kind: 'Locations', row: LOCATION },
    });

    const component = fixture.componentInstance;

    expect(component['editing']()).toBe(true);
    expect(component['title']()).toBe('Edit branch');
    expect(component['code']()).toBe('BLR');
    expect(component['name']()).toBe('Bengaluru');
  });

  it('Location_WithNoCode_CannotBeSaved', async () => {
    const fixture = await render(MasterEditDialog, {
      api: api(),
      inputs: { kind: 'Locations' },
    });

    const component = fixture.componentInstance;

    component['name'].set('Bengaluru');

    // Everything joins on the code, so a branch without one is unusable.
    expect(component['canSubmit']()).toBe(false);

    component['code'].set('BLR');

    expect(component['canSubmit']()).toBe(true);
  });

  it('Vendor_NeedsOnlyAName', async () => {
    const fixture = await render(MasterEditDialog, {
      api: api(),
      inputs: { kind: 'Vendors' },
    });

    const component = fixture.componentInstance;

    component['name'].set('Dell India');

    // Contact details are frequently unknown when the vendor is first added.
    expect(component['canSubmit']()).toBe(true);
  });

  it('SaveLocation_OnAnExistingRow_UpdatesRatherThanAdds', async () => {
    const addLocation = vi.fn(() => of({ id: 1, name: 'x' }));
    const updateLocation = vi.fn(() => of(undefined));

    const fixture = await render(MasterEditDialog, {
      api: api({ addLocation, updateLocation }),
      inputs: { kind: 'Locations', row: LOCATION },
    });

    fixture.componentInstance['submit']();

    expect(updateLocation).toHaveBeenCalledOnce();
    expect(addLocation).not.toHaveBeenCalled();

    const [locationId, request] = updateLocation.mock.calls[0] as unknown as [
      number,
      { isHeadOffice: boolean },
    ];

    expect(locationId).toBe(3);

    // Carried through rather than reset: nothing on this form edits it, and
    // sending false would quietly demote the head office.
    expect(request.isHeadOffice).toBe(false);
  });

  it('SaveVendor_WithBlankContactFields_SendsNullRatherThanEmptyStrings', async () => {
    const addVendor = vi.fn(() => of({ id: 1, name: 'x' }));

    const fixture = await render(MasterEditDialog, {
      api: api({ addVendor }),
      inputs: { kind: 'Vendors' },
    });

    const component = fixture.componentInstance;

    component['name'].set('New Vendor');
    component['submit']();

    const [request] = addVendor.mock.calls[0] as unknown as [
      { contactPerson: string | null; phone: string | null },
    ];

    expect(request.contactPerson).toBeNull();
    expect(request.phone).toBeNull();
  });

  it('SaveEmployee_OnAnExistingRow_Updates', async () => {
    const updateEmployee = vi.fn(() => of(undefined));

    const fixture = await render(MasterEditDialog, {
      api: api({ updateEmployee }),
      inputs: { kind: 'Employees', row: EMPLOYEE },
    });

    fixture.componentInstance['submit']();

    expect(updateEmployee).toHaveBeenCalledOnce();

    const [employeeId, request] = updateEmployee.mock.calls[0] as unknown as [
      number,
      { employeeCode: string; fullName: string },
    ];

    expect(employeeId).toBe(9);
    expect(request.employeeCode).toBe('EMP-0009');
    expect(request.fullName).toBe('Suresh Kumar');
  });

  it('Save_OnSuccess_ClosesTheDialog', async () => {
    const fixture = await render(MasterEditDialog, {
      api: api({ addVendor: () => of({ id: 1, name: 'x' }) }),
      inputs: { kind: 'Vendors' },
    });

    const component = fixture.componentInstance;

    component['visible'].set(true);
    component['name'].set('New Vendor');
    component['submit']();

    fixture.detectChanges();
    await fixture.whenStable();

    expect(component['visible']()).toBe(false);
  });

  it('Save_WhenTheServerRefuses_ShowsItsOwnWording', async () => {
    const fixture = await render(MasterEditDialog, {
      api: api({ addVendor: () => apiError(409, 'A vendor called Dell India already exists.') }),
      inputs: { kind: 'Vendors' },
    });

    const component = fixture.componentInstance;

    component['visible'].set(true);
    component['name'].set('Dell India');
    component['submit']();

    fixture.detectChanges();
    await fixture.whenStable();

    // The server names the duplicate, which is what somebody needs to fix it.
    expect(component['error']()).toBe('A vendor called Dell India already exists.');
    expect(component['visible']()).toBe(true);
  });

  it.each([
    ['Locations' as const, ['Branch code', 'Branch name']],
    ['Vendors' as const, ['Vendor name', 'Contact person', 'Phone', 'Email']],
    ['Employees' as const, ['Employee code', 'Full name', 'Email', 'Phone', 'Branch']],
  ])('WhenOpen_For%s_AsksOnlyForThatKindsFields', async (kind, expected) => {
    const fixture = await render(MasterEditDialog, { api: api(), inputs: { kind } });

    await open(fixture);

    const labels = [...document.querySelectorAll('.field__label')].map((element) =>
      (element.textContent ?? '').trim(),
    );

    // One dialog serves three masters, so the wrong branch showing is a form
    // asking a vendor for its branch code — and every field on screen is one
    // somebody will try to fill in.
    expect(labels).toEqual(expected);
  });

  it('WhenOpen_ForABranch_SaysWhyTheCodeMatters', async () => {
    const fixture = await render(MasterEditDialog, {
      api: api(),
      inputs: { kind: 'Locations' },
    });

    await open(fixture);

    // Assets, employees and movements all join on it. Somebody editing a branch
    // has no way to know that from the field name alone.
    expect(dialogText()).toContain('Everything else joins on this');
  });

  it('WhenOpen_AndTheServerRefuses_PutsTheReasonOnScreen', async () => {
    const fixture = await render(MasterEditDialog, {
      api: api({ addVendor: () => apiError(409, 'A vendor called Dell India already exists.') }),
      inputs: { kind: 'Vendors' },
    });

    await open(fixture);

    const component = fixture.componentInstance;

    component['name'].set('Dell India');
    component['submit']();

    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    // Held in a template branch: the signal carrying it is not the same as
    // anybody reading it.
    expect(dialogText()).toContain('already exists');
  });

  it('Submit_WhenIncomplete_DoesNotCallTheServer', async () => {
    const addVendor = vi.fn(() => of({ id: 1, name: 'x' }));

    const fixture = await render(MasterEditDialog, {
      api: api({ addVendor }),
      inputs: { kind: 'Vendors' },
    });

    fixture.componentInstance['submit']();

    expect(addVendor).not.toHaveBeenCalled();
  });

  it('AddLocation_SendsTheCodeAndTheName', async () => {
    const addLocation = vi.fn(() => of({ id: 8, name: 'Chennai' }));

    const fixture = await render(MasterEditDialog, {
      api: api({ addLocation }),
      inputs: { kind: 'Locations' },
    });

    const component = fixture.componentInstance;

    component['code'].set('  MAA  ');
    component['name'].set('  Chennai  ');
    component['submit']();

    // Trimmed, because the code is what everything else joins on and " MAA"
    // matches nothing.
    expect(addLocation).toHaveBeenCalledWith('MAA', 'Chennai');
  });

  it('UpdateLocation_OnTheHeadOffice_KeepsItTheHeadOffice', async () => {
    const updateLocation = vi.fn(() => of(undefined));

    const fixture = await render(MasterEditDialog, {
      api: api({ updateLocation }),
      inputs: {
        kind: 'Locations',
        row: { ...LOCATION, id: 1, locationCode: 'HO', locationName: 'Head Office', isHeadOffice: true },
      },
    });

    fixture.componentInstance['name'].set('Head Office (Bengaluru)');
    fixture.componentInstance['submit']();

    const [, body] = updateLocation.mock.calls[0] as unknown as [
      number,
      { isHeadOffice: boolean },
    ];

    // The form never asks about this, so it has to be carried through. Renaming
    // the head office would otherwise demote it, and there is exactly one.
    expect(body.isHeadOffice).toBe(true);
  });

  it('AddEmployee_SendsTheCodeNameAndBranch', async () => {
    const addEmployee = vi.fn(() => of({ id: 12, name: 'Asha Rao' }));

    const fixture = await render(MasterEditDialog, {
      api: api({ addEmployee }),
      inputs: { kind: 'Employees' },
    });

    const component = fixture.componentInstance;

    component['code'].set('EMP-0012');
    component['name'].set('Asha Rao');
    component['locationId'].set(3);
    component['submit']();

    const [body] = addEmployee.mock.calls[0] as unknown as [
      { employeeCode: string; fullName: string; locationId: number | null; email: string | null },
    ];

    expect(body.employeeCode).toBe('EMP-0012');
    expect(body.fullName).toBe('Asha Rao');
    expect(body.locationId).toBe(3);

    // Blank optional fields go as null, not "". An empty string is a value the
    // register then has to display, and "" is not a contact address.
    expect(body.email).toBeNull();
  });

  it('Employee_WithANameButNoCode_CannotBeSaved', async () => {
    const fixture = await render(MasterEditDialog, {
      api: api(),
      inputs: { kind: 'Employees' },
    });

    fixture.componentInstance['name'].set('Asha Rao');

    // Unlike a vendor, an employee needs both: the code is what allocations,
    // transfers and acknowledgements all reference.
    expect(fixture.componentInstance['canSubmit']()).toBe(false);
  });

  it('Employee_WithACodeButNoName_CannotBeSaved', async () => {
    const fixture = await render(MasterEditDialog, {
      api: api(),
      inputs: { kind: 'Employees' },
    });

    fixture.componentInstance['code'].set('EMP-0012');

    expect(fixture.componentInstance['canSubmit']()).toBe(false);
  });
});
