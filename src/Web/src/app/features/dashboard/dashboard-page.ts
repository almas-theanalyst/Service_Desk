import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { DxButtonModule } from 'devextreme-angular';

import {
  DashboardApi,
  NotificationsApi,
  ServiceDeskApi,
} from '../../core/api/api.contracts';
import { Capabilities } from '../../core/auth/capabilities';
import { SessionService } from '../../core/auth/session.service';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { EmptyState } from '../../shared/ui/empty-state';
import { KpiCard } from '../../shared/ui/kpi-card';
import { PriorityDot } from '../../shared/ui/priority-dot';
import { StatusChip } from '../../shared/ui/status-chip';

const ICONS = {
  box: 'M4 4h7v7H4zM13 4h7v7h-7zM4 13h7v7H4zM13 13h7v7h-7z',
  user: 'M12 12a4 4 0 100-8 4 4 0 000 8zM4 20a8 8 0 0116 0',
  ticket: 'M4 13a8 8 0 0116 0M4 13v4a2 2 0 002 2h1v-6H4m16 0h-3v6h1a2 2 0 002-2v-4',
  document: 'M6 3h9l4 4v14H6zM14 3v5h5',
  camera: 'M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14 14h3v3h-3zM20 17v3h-3',
};

/**
 * What is waiting, before anything is opened.
 *
 * The five figures are the five things that go wrong: assets nobody is tracking,
 * assets nobody has returned, tickets nobody has answered, contracts about to
 * lapse and a verification cycle nobody is finishing. Each is a link, because a
 * number that cannot be drilled into is a number that gets ignored.
 *
 * Every count comes from one summary call rather than five list calls the screen
 * then counts — counting rows in the browser to make a headline is how a
 * dashboard ends up disagreeing with the screen it links to.
 */
@Component({
  selector: 'ams-dashboard-page',
  imports: [DatePipe, DxButtonModule, EmptyState, KpiCard, PriorityDot, StatusChip],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './dashboard-page.html',
  styleUrl: './dashboard-page.scss',
})
export class DashboardPage {
  private readonly dashboard = inject(DashboardApi);
  private readonly desk = inject(ServiceDeskApi);
  private readonly notifications = inject(NotificationsApi);
  private readonly refresh = inject(RefreshBus);
  private readonly router = inject(Router);

  protected readonly session = inject(SessionService);

  protected readonly today = signal(new Date());

  private readonly summaryResource = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.dashboard.summary(),
  });

  private readonly ticketsResource = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.desk.list(true),
  });

  private readonly activityResource = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.notifications.list(),
  });

  protected readonly firstName = computed(() => this.session.displayName().split(' ')[0]);

  protected readonly tickets = computed(() => (this.ticketsResource.value() ?? []).slice(0, 5));

  protected readonly activity = computed(() => (this.activityResource.value() ?? []).slice(0, 6));

  protected readonly canRaiseTicket = computed(() => this.session.has(Capabilities.requestCreate));

  protected readonly canCreateAsset = computed(() => this.session.has(Capabilities.assetEdit));

  protected readonly heroLine = computed(() => {
    const summary = this.summaryResource.value();

    if (!summary) {
      return 'Loading today’s position…';
    }

    return [
      `${summary.openTicketCount} open tickets`,
      `${summary.expiringContractCount} contracts expiring soon`,
      `${summary.verificationPendingCount} assets still to verify`,
    ].join(' · ');
  });

  protected readonly kpis = computed(() => {
    const summary = this.summaryResource.value();

    return [
      { value: summary?.activeAssetCount ?? '—', label: 'Active assets', icon: ICONS.box, tone: 'ink' as const, path: '/assets' },
      { value: summary?.allocatedCount ?? '—', label: 'Allocated', icon: ICONS.user, tone: 'ink' as const, path: '/allocations' },
      { value: summary?.openTicketCount ?? '—', label: 'Open tickets', icon: ICONS.ticket, tone: 'brand' as const, path: '/service-desk' },
      { value: summary?.expiringContractCount ?? '—', label: 'Contracts expiring', icon: ICONS.document, tone: 'brand' as const, path: '/contracts' },
      { value: summary?.verificationPendingCount ?? '—', label: 'Verification pending', icon: ICONS.camera, tone: 'warn' as const, path: '/verification' },
    ];
  });

  protected go(path: string): void {
    void this.router.navigate([path]);
  }
}
