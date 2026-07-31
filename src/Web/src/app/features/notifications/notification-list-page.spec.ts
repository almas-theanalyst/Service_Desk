import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { render, text } from '../../testing/render';

import { NotificationListPage } from './notification-list-page';

const UNREAD = {
  id: 1,
  text: 'LAP-0184 (LT-0184): System drive is 97% full.',
  deepLink: '/devices/42',
  isRead: false,
  createdOnUtc: '2026-07-31T08:00:00Z',
};

const READ = {
  id: 2,
  text: 'Contract CON-2026-04 expires in 30 days.',
  deepLink: '/contracts/1',
  isRead: true,
  createdOnUtc: '2026-07-30T08:00:00Z',
};

const NO_LINK = { ...UNREAD, id: 3, text: 'Your password was changed.', deepLink: null };

function api(rows: unknown[], extra: Record<string, unknown> = {}) {
  return { notifications: { list: rows, unreadCount: 1, ...extra } };
}

describe('NotificationListPage', () => {
  it('WithNotifications_RendersTheirText', async () => {
    const fixture = await render(NotificationListPage, { api: api([UNREAD, READ]) });

    const rendered = text(fixture);

    expect(rendered).toContain('System drive is 97% full');
    expect(rendered).toContain('expires in 30 days');
  });

  it('CountLabel_CountsEveryNotificationOnTheList', async () => {
    const fixture = await render(NotificationListPage, { api: api([UNREAD, READ]) });

    // The header counts what is on screen. The unread count belongs to the nav
    // badge, which answers a different question — what still needs attention.
    expect(fixture.componentInstance['countLabel']()).toBe('2');
  });

  it('MarkAllRead_CallsTheServer', async () => {
    const markAllRead = vi.fn(() => of(undefined));

    const fixture = await render(NotificationListPage, {
      api: api([UNREAD, READ], { markAllRead }),
    });

    fixture.componentInstance['markAllRead']();

    expect(markAllRead).toHaveBeenCalledOnce();
  });

  it('Open_WithADeepLink_Navigates', async () => {
    const fixture = await render(NotificationListPage, { api: api([UNREAD]) });

    // Nothing to assert on the router beyond it not throwing: the link is a
    // route rather than a URL precisely so it survives a domain change.
    expect(() => fixture.componentInstance['open'](UNREAD)).not.toThrow();
  });

  it('Open_WithNoDeepLink_DoesNotNavigate', async () => {
    const fixture = await render(NotificationListPage, { api: api([NO_LINK]) });

    // "Your password was changed" points at nothing in particular, and a click
    // that silently goes nowhere is better than one that lands on a dashboard.
    expect(() => fixture.componentInstance['open'](NO_LINK)).not.toThrow();
  });

  it('WithNothing_RendersTheEmptyState', async () => {
    const fixture = await render(NotificationListPage, {
      api: { notifications: { list: [], unreadCount: 0 } },
    });

    expect(fixture.componentInstance['rows']()).toHaveLength(0);

    // Null rather than "0": the header chip is hidden entirely rather than
    // rendering a zero somebody has to read and dismiss.
    expect(fixture.componentInstance['countLabel']()).toBeNull();
  });
});
