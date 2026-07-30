import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { DxButtonModule } from 'devextreme-angular';

import { AllocationsApi } from '../../core/api/api.contracts';
import type { AllocationListItem } from '../../core/api/models';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';
import { AssetCard } from '../../shared/ui/asset-card';
import { EmptyState } from '../../shared/ui/empty-state';
import { PageHeader } from '../../shared/ui/page-header';

/** A `mine()` row plus the one line of supporting text `ams-asset-card` wants. */
interface MyAssetRow extends AllocationListItem {
  readonly meta: string;
}

function formatDate(value: string): string {
  return new Date(value).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' });
}

/**
 * What is on my desk right now.
 *
 * `AllocationsApi.mine()` reads the employee id off the signed-in token — there
 * is no `?employeeId=` here to tamper with, so this screen can never become a
 * window onto someone else's holdings by editing a query string.
 *
 * The return flow is a request, not a return: pressing the button sets
 * `ReturnRequestedOn` and the asset stays allocated until an administrator
 * receives it back. Showing a disabled "Return requested…" pill instead of a
 * live button in that state is what stops an employee from firing the request
 * twice and wondering why nothing happened the second time.
 *
 * "Report issue" hands off to Service Desk rather than opening a ticket dialog
 * here — that dialog belongs to the Service Desk screen, and duplicating it
 * would mean two places disagree about what a ticket looks like. Once Service
 * Desk accepts an asset id on its route, this becomes a deep link that lands on
 * a pre-filled form instead of a blank one.
 */
@Component({
  selector: 'ams-my-assets-page',
  imports: [AssetCard, DxButtonModule, EmptyState, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ams-page-header title="My assets" [count]="countLabel()" />

    @if (rows().length === 0) {
      <ams-empty-state
        title="Nothing allocated to you"
        message="Assets you are issued will show up here."
      />
    } @else {
      <div class="grid">
        @for (row of rows(); track row.id) {
          <ams-asset-card [name]="row.assetName" [number]="row.assetNumber" [meta]="row.meta">
            @if (row.status === 'Active') {
              <dx-button
                stylingMode="outlined"
                text="Request return"
                (onClick)="requestReturn(row)"
              />
            } @else if (row.status === 'ReturnRequested') {
              <span class="pill">Return requested…</span>
            }
            <dx-button stylingMode="text" text="Report issue" (onClick)="reportIssue()" />
          </ams-asset-card>
        }
      </div>
    }
  `,
  styles: `
    .grid {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(18.75rem, 1fr));
      gap: 0.8125rem;
    }

    .pill {
      padding: 0.4375rem 0.875rem;
      font-size: 0.71875rem;
      font-weight: 600;
      color: var(--ams-muted);
      background: var(--ams-hairline);
      border-radius: var(--ams-pill);
    }
  `,
})
export class MyAssetsPage {
  private readonly allocations = inject(AllocationsApi);
  private readonly refresh = inject(RefreshBus);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);

  private readonly mine = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.allocations.mine(),
  });

  protected readonly rows = computed<readonly MyAssetRow[]>(() =>
    (this.mine.value() ?? []).map((allocation) => ({
      ...allocation,
      meta: this.buildMeta(allocation),
    })),
  );

  protected readonly countLabel = computed(() => `${this.rows().length}`);

  protected requestReturn(row: MyAssetRow): void {
    this.allocations.requestReturn(row.id).subscribe({
      next: () => {
        this.toast.success('Return requested — an administrator will arrange pickup.');
        this.refresh.bump();
      },
      error: (error: unknown) => {
        this.toast.failure(error, 'The return request could not be sent.');
      },
    });
  }

  protected reportIssue(): void {
    // The ticket form lives on Service Desk, not here — this screen would only
    // ever duplicate it. Until Service Desk accepts an asset id on its route
    // this is a plain navigation; the employee re-picks the asset once there.
    void this.router.navigate(['/service-desk']);
  }

  private buildMeta(allocation: AllocationListItem): string {
    const allocated = `Allocated ${formatDate(allocation.allocatedOnUtc)}`;

    if (allocation.isOverdue) {
      return `${allocated} · overdue`;
    }

    if (allocation.expectedReturnDate) {
      return `${allocated} · due back ${formatDate(allocation.expectedReturnDate)}`;
    }

    return allocated;
  }
}
