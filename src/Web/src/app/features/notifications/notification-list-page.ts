import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { DxButtonModule } from 'devextreme-angular';
import { DxTemplateModule } from 'devextreme-angular/core';

import { NotificationsApi } from '../../core/api/api.contracts';
import type { NotificationItem } from '../../core/api/models';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';
import { EmptyState } from '../../shared/ui/empty-state';
import { PageHeader } from '../../shared/ui/page-header';

/**
 * Everything the system has told this user, newest first.
 *
 * Read state is the whole point of the screen, so it is the loudest thing on
 * it: unread rows carry the brand wash and a filled dot, read rows go flat —
 * not because unread notifications need decoration, but because a list where
 * every row looks the same is a list nobody can tell they have already dealt
 * with, and "mark all read" stops meaning anything if there was nothing to
 * distinguish it from.
 *
 * A row with a `link` is a `dx-button` with a content template rather than a
 * `div` with a click handler (the same reasoning as `KpiCard`): it has to be
 * reachable by keyboard and announced by a screen reader, and DevExtreme is
 * the only control library this app is allowed to reach for. A row without a
 * link renders as plain markup instead of a disabled button, because a
 * control that can never do anything is not a control — it is decoration
 * pretending to be one.
 */
@Component({
  selector: 'ams-notification-list-page',
  imports: [DatePipe, DxButtonModule, DxTemplateModule, EmptyState, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="wrap">
      <ams-page-header title="Notifications" [count]="countLabel()">
        <dx-button stylingMode="text" text="Mark all read" (onClick)="markAllRead()" />
      </ams-page-header>

      @if (rows().length === 0) {
        <ams-empty-state
          title="Nothing here"
          message="Notifications appear here as things happen across the register."
        />
      } @else {
        <div class="list">
          @for (item of rows(); track item.id) {
            @if (item.deepLink) {
              <dx-button
                class="item"
                [class.item--unread]="!item.isRead"
                stylingMode="text"
                width="100%"
                [elementAttr]="{ 'aria-label': item.text }"
                (onClick)="open(item)"
              >
                <div *dxTemplate="let data of 'content'" class="row__body">
                  <span class="row__dot" [class.row__dot--unread]="!item.isRead"></span>
                  <span class="row__text">{{ item.text }}</span>
                  <span class="row__when ams-mono">{{ item.createdOnUtc | date: 'd MMM' }}</span>
                </div>
              </dx-button>
            } @else {
              <div class="item row--plain" [class.item--unread]="!item.isRead">
                <span class="row__dot" [class.row__dot--unread]="!item.isRead"></span>
                <span class="row__text">{{ item.text }}</span>
                <span class="row__when ams-mono">{{ item.createdOnUtc | date: 'd MMM' }}</span>
              </div>
            }
          }
        </div>
      }
    </div>
  `,
  styles: `
    .wrap {
      max-width: 40rem;
    }

    .list {
      background: var(--ams-surface);
      border: 0.0625rem solid var(--ams-line);
      border-radius: var(--ams-radius);
      overflow: hidden;
    }

    .item {
      display: block;
      border-top: 0.0625rem solid var(--ams-hairline);
      border-radius: 0;
      text-align: left;
    }

    .item:first-child {
      border-top: none;
    }

    .item--unread {
      background: var(--ams-brand-wash);
    }

    .item--plain {
      display: flex;
      gap: 0.75rem;
      padding: 0.8125rem 1.125rem;
    }

    .row__body {
      display: flex;
      gap: 0.75rem;
      padding: 0.8125rem 1.125rem;
      align-items: flex-start;
    }

    .row__dot {
      width: 0.5rem;
      height: 0.5rem;
      border-radius: var(--ams-pill);
      background: var(--ams-faint);
      margin-top: 0.3125rem;
      flex: none;
    }

    .row__dot--unread {
      background: var(--ams-brand);
    }

    .row__text {
      flex: 1;
      font-size: 0.78125rem;
      color: var(--ams-ink-soft);
      line-height: 1.5;
    }

    .row__when {
      font-size: 0.65625rem;
      color: var(--ams-faint);
      flex: none;
    }
  `,
})
export class NotificationListPage {
  private readonly notifications = inject(NotificationsApi);
  private readonly refresh = inject(RefreshBus);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);

  private readonly listResource = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.notifications.list(),
  });

  protected readonly rows = computed<readonly NotificationItem[]>(
    () => this.listResource.value() ?? [],
  );

  protected readonly countLabel = computed(() =>
    this.rows().length > 0 ? `${this.rows().length}` : null,
  );

  protected open(notification: NotificationItem): void {
    if (notification.deepLink) {
      void this.router.navigate([notification.deepLink]);
    }
  }

  protected markAllRead(): void {
    this.notifications.markAllRead().subscribe({
      next: () => {
        this.toast.success('All notifications marked read');
        this.refresh.bump();
      },
      error: (error: unknown) => {
        this.toast.failure(error, 'Notifications could not be marked read.');
      },
    });
  }
}
