import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { DxButtonModule, DxDropDownButtonModule, DxTextBoxModule } from 'devextreme-angular';

import { DashboardApi } from '../api/api.contracts';
import type { NavBadges } from '../api/models';
import { SessionService } from '../auth/session.service';
import { NAV_ITEMS } from '../nav/nav-items';
import { ThemeService } from '../theme/theme.service';
import { RefreshBus } from '../ui/refresh-bus';

/**
 * The signed-in frame: topbar, capability-filtered nav, and the router outlet
 * everything else renders into.
 *
 * Two decisions worth recording.
 *
 * **Badges come from one call.** Nineteen nav entries with counts would be
 * nineteen queries on every navigation. `GET /api/dashboard/nav-badges` returns
 * a single row, and the shell re-reads it when `RefreshBus` says something
 * changed — so approving an allocation decrements the badge without any screen
 * knowing the badge exists.
 *
 * **Nav is filtered by capability, not by role.** A user holds many roles, and
 * an administrator can move a capability between roles at runtime; nav built
 * from role names goes stale the first time someone does that, silently.
 */
@Component({
  selector: 'ams-shell',
  imports: [
    DxButtonModule,
    DxDropDownButtonModule,
    DxTextBoxModule,
    RouterLink,
    RouterLinkActive,
    RouterOutlet,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
})
export class Shell {
  private readonly dashboard = inject(DashboardApi);
  private readonly refresh = inject(RefreshBus);
  private readonly router = inject(Router);
  private readonly theme = inject(ThemeService);

  protected readonly session = inject(SessionService);

  protected readonly search = signal('');

  private readonly badgesResource = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.dashboard.navBadges(),
  });

  protected readonly badges = computed<NavBadges | null>(() => this.badgesResource.value() ?? null);

  protected readonly items = computed(() =>
    NAV_ITEMS.filter(
      (item) => item.capability === null || this.session.capabilities().includes(item.capability),
    ).map((item) => ({
      ...item,
      count: item.badge ? (this.badges()?.[item.badge] ?? 0) : 0,
    })),
  );

  protected readonly unread = computed(() => this.badges()?.unreadNotifications ?? 0);

  protected readonly userMenu = computed(() => [
    { id: 'theme', text: this.theme.mode() === 'dark' ? 'Light theme' : 'Dark theme' },
    { id: 'mfa', text: 'Two-factor authentication' },
    { id: 'signout', text: 'Sign out' },
  ]);

  protected goToNotifications(): void {
    void this.router.navigate(['/notifications']);
  }

  protected onUserMenu(id: string): void {
    if (id === 'theme') {
      this.theme.toggle();
      return;
    }

    if (id === 'mfa') {
      void this.router.navigate(['/security/mfa']);
      return;
    }

    this.session.signOut();
    void this.router.navigate(['/login']);
  }

  /**
   * Global search hands the term to whichever list is open rather than opening a
   * results page. The design's search sits above a grid that already filters,
   * and a separate results screen would be a second way to find the same row.
   */
  protected submitSearch(): void {
    const term = this.search().trim();

    void this.router.navigate([], {
      queryParams: { q: term || null },
      queryParamsHandling: 'merge',
    });
  }
}
