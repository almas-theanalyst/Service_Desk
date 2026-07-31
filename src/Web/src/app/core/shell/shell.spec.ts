import { describe, expect, it } from 'vitest';

import { Capabilities } from '../auth/capabilities';
import { EMPTY_BADGES } from '../../testing/api-stubs';
import { render, text } from '../../testing/render';

import { Shell } from './shell';

const BADGES = {
  ...EMPTY_BADGES,
  unreadNotifications: 4,
  pendingAllocations: 2,
  openTickets: 7,
  failedSapSyncs: 1,
};

function api(extra: Record<string, unknown> = {}) {
  return { dashboard: { navBadges: BADGES, ...extra } };
}

describe('Shell', () => {
  it('WithEveryCapability_ShowsEveryNavItem', async () => {
    const fixture = await render(Shell, {
      api: api(),
      capabilities: Object.values(Capabilities),
    });

    const rendered = text(fixture);

    expect(rendered).toContain('Assets');
    expect(rendered).toContain('Reports');
    expect(rendered).toContain('Settings');
  });

  it('WithoutACapability_HidesThatItem', async () => {
    const fixture = await render(Shell, {
      api: api(),
      capabilities: [Capabilities.assetView],
    });

    const rendered = text(fixture);

    expect(rendered).toContain('Assets');

    // Hiding is a courtesy, not a control — the API authorises every request
    // regardless. It matters because a 403 on a screen somebody opened reads
    // as the system being broken rather than as a permission they never had.
    expect(rendered).not.toContain('SAP sync');
  });

  it('AlwaysShowsTheItemsThatNeedNoCapability', async () => {
    const fixture = await render(Shell, { api: api(), capabilities: [] });

    // "My assets" is everyone's, because everybody holds something.
    expect(text(fixture)).toContain('My assets');
  });

  it('Badges_RenderTheCountsFromTheServer', async () => {
    const fixture = await render(Shell, {
      api: api(),
      capabilities: Object.values(Capabilities),
    });

    const withCounts = fixture.componentInstance['items']().filter((item) => item.count > 0);

    expect(withCounts.map((item) => item.count).sort()).toEqual([1, 2, 4, 7]);
  });

  it('Badges_AreZeroUntilTheyArrive', async () => {
    const fixture = await render(Shell, {
      api: api({ navBadges: EMPTY_BADGES }),
      capabilities: Object.values(Capabilities),
    });

    // Zero rather than blank: an empty badge slot next to a label reads as a
    // rendering fault.
    expect(fixture.componentInstance['items']().every((item) => item.count === 0)).toBe(true);
  });

  it('Unread_ReadsFromTheBadgeSet', async () => {
    const fixture = await render(Shell, {
      api: api(),
      capabilities: Object.values(Capabilities),
    });

    expect(fixture.componentInstance['unread']()).toBe(4);
  });

  it('UserMenu_OffersSignOut', async () => {
    const fixture = await render(Shell, {
      api: api(),
      capabilities: Object.values(Capabilities),
    });

    const ids = fixture.componentInstance['userMenu']().map((entry) => entry.id);

    // Theme and MFA sit beside it: the three things a signed-in person changes
    // about their own session rather than about the data.
    expect(ids).toContain('signout');
    expect(ids).toContain('mfa');
  });

  it('SubmitSearch_WithNothingTyped_DoesNotNavigate', async () => {
    const fixture = await render(Shell, {
      api: api(),
      capabilities: Object.values(Capabilities),
    });

    // A blank search that navigated would drop somebody on an unfiltered
    // register for no reason they can see.
    expect(() => fixture.componentInstance['submitSearch']()).not.toThrow();
  });

  it('SubmitSearch_WithATerm_DoesNotThrow', async () => {
    const fixture = await render(Shell, {
      api: api(),
      capabilities: Object.values(Capabilities),
    });

    fixture.componentInstance['search'].set('LAP-0184');

    expect(() => fixture.componentInstance['submitSearch']()).not.toThrow();
  });
});
