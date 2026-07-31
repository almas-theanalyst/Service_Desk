import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { Capabilities } from '../../core/auth/capabilities';
import { apiError } from '../../testing/api-stubs';
import { render, text } from '../../testing/render';

import { SettingsPage } from './settings-page';

const DEFAULT_PROFILE = {
  id: 1,
  profileName: 'Primary relay',
  host: 'smtp.example.com',
  port: 587,
  useSsl: true,
  fromAddress: 'ams@example.com',
  username: 'ams-mailer',
  hasPassword: true,
  isDefault: true,
  isActive: true,
};

const SECOND_PROFILE = {
  ...DEFAULT_PROFILE,
  id: 2,
  profileName: 'Backup relay',
  isDefault: false,
  hasPassword: false,
};

const CATEGORIES = [
  {
    id: 1,
    categoryName: 'Hardware',
    subCategories: [{ id: 10, subCategoryName: 'Laptop' }],
  },
  { id: 2, categoryName: 'Access', subCategories: [] },
];

const ADMIN = [Capabilities.settingsManage, Capabilities.requestView];

function api(profiles: unknown[], extra: Record<string, unknown> = {}) {
  return {
    settings: { emailProfiles: profiles, ...extra },
    serviceDesk: { categories: CATEGORIES },
  };
}

describe('SettingsPage', () => {
  it('WithProfiles_ShowsThemAndWhichIsDefault', async () => {
    const fixture = await render(SettingsPage, {
      api: api([DEFAULT_PROFILE, SECOND_PROFILE]),
      capabilities: ADMIN,
    });

    expect(text(fixture)).toContain('Primary relay');
    expect(fixture.componentInstance['defaultId']()).toBe(1);
  });

  it('WithNoProfiles_HasNoDefault', async () => {
    const fixture = await render(SettingsPage, { api: api([]), capabilities: ADMIN });

    // Nothing sends until somebody configures a profile, and the screen must
    // not imply otherwise by showing a default that does not exist.
    expect(fixture.componentInstance['defaultId']()).toBeNull();
  });

  it('SetDefault_ChangesTheProfileEverythingSendsThrough', async () => {
    const setDefaultEmailProfile = vi.fn(() => of(undefined));

    const fixture = await render(SettingsPage, {
      api: api([DEFAULT_PROFILE, SECOND_PROFILE], { setDefaultEmailProfile }),
      capabilities: ADMIN,
    });

    fixture.componentInstance['setDefault'](2);

    expect(setDefaultEmailProfile).toHaveBeenCalledWith(2);
  });

  it('SetDefault_OnTheOneAlreadyDefault_DoesNothing', async () => {
    const setDefaultEmailProfile = vi.fn(() => of(undefined));

    const fixture = await render(SettingsPage, {
      api: api([DEFAULT_PROFILE], { setDefaultEmailProfile }),
      capabilities: ADMIN,
    });

    fixture.componentInstance['setDefault'](1);

    // A no-op round trip that writes an audit row for a change nobody made.
    expect(setDefaultEmailProfile).not.toHaveBeenCalled();
  });

  it('SendTest_NeedsBothADefaultProfileAndAnAddress', async () => {
    const fixture = await render(SettingsPage, {
      api: api([DEFAULT_PROFILE]),
      capabilities: ADMIN,
    });

    const component = fixture.componentInstance;

    expect(component['canSendTest']()).toBe(false);

    component['testAddress'].set('someone@example.com');

    expect(component['canSendTest']()).toBe(true);
  });

  it('SendTest_WithNoProfileConfigured_StaysDisabled', async () => {
    const fixture = await render(SettingsPage, { api: api([]), capabilities: ADMIN });

    const component = fixture.componentInstance;

    component['testAddress'].set('someone@example.com');

    // There is nothing to send through, and the server would refuse it.
    expect(component['canSendTest']()).toBe(false);
  });

  it('SendTest_SendsThroughTheDefaultProfile', async () => {
    const sendTestEmail = vi.fn(() => of(undefined));

    const fixture = await render(SettingsPage, {
      api: api([DEFAULT_PROFILE, SECOND_PROFILE], { sendTestEmail }),
      capabilities: ADMIN,
    });

    const component = fixture.componentInstance;

    component['testAddress'].set('someone@example.com');
    component['sendTestEmail']();

    // Testing a non-default profile would report on a configuration that is
    // not the one in use — the server refuses it for the same reason.
    expect(sendTestEmail).toHaveBeenCalledWith(1, 'someone@example.com');
  });

  it('SendTest_WhenItFails_StopsShowingItAsSending', async () => {
    const fixture = await render(SettingsPage, {
      api: api([DEFAULT_PROFILE], { sendTestEmail: () => apiError(409, 'Not the default.') }),
      capabilities: ADMIN,
    });

    const component = fixture.componentInstance;

    component['testAddress'].set('someone@example.com');
    component['sendTestEmail']();

    fixture.detectChanges();
    await fixture.whenStable();

    expect(component['sendingTest']()).toBe(false);
  });

  it('TicketCategories_AreShownReadOnly', async () => {
    const fixture = await render(SettingsPage, {
      api: api([DEFAULT_PROFILE]),
      capabilities: ADMIN,
    });

    const rendered = text(fixture);

    expect(rendered).toContain('Hardware');

    // Reference data: adding one re-slices every report grouped by it, so the
    // server offers no write endpoint and the screen does not pretend it does.
    expect(rendered).toContain('Reference data');
  });

  it('Password_IsNeverRendered', async () => {
    const fixture = await render(SettingsPage, {
      api: api([DEFAULT_PROFILE]),
      capabilities: ADMIN,
    });

    // The response carries hasPassword, never the password itself. A screen
    // that displayed one would put it in every browser cache.
    expect(text(fixture)).not.toContain('ams-mailer-password');
  });
});
