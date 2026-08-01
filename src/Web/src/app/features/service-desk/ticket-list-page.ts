import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { DxButtonModule } from 'devextreme-angular';
import { of } from 'rxjs';

import { ServiceDeskApi } from '../../core/api/api.contracts';
import type { RequestHistoryEntry, RequestListItem, RequestTransition } from '../../core/api/models';
import { Capabilities } from '../../core/auth/capabilities';
import { SessionService } from '../../core/auth/session.service';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';
import { AmsGridColumn, EntityGrid } from '../../shared/ui/entity-grid';
import { EmptyState } from '../../shared/ui/empty-state';
import { PageHeader } from '../../shared/ui/page-header';
import { SegmentedFilter } from '../../shared/ui/segmented-filter';
import { StatusChip } from '../../shared/ui/status-chip';

import { TicketFormDialog } from './ticket-form-dialog';

const COLUMNS: readonly AmsGridColumn[] = [
  { dataField: 'requestNumber', caption: 'Ticket', width: 130, kind: 'mono' },
  { dataField: 'subject', caption: 'Subject', minWidth: 220, kind: 'strong' },
  { dataField: 'priority', caption: 'Priority', width: 110, kind: 'priority' },
  { dataField: 'requesterName', caption: 'Requester', width: 150 },
  { dataField: 'assigneeDisplay', caption: 'Assignee', width: 150, kind: 'muted' },
  { dataField: 'status', caption: 'Status', width: 130, kind: 'status' },
];

/** The one forward move a ticket can make with a click, keyed by its current status. */
/**
 * The move to offer from each status.
 *
 * Named after the endpoint that performs it rather than the status it lands in:
 * the server owns which transitions are legal, and a client that reasoned in
 * target states would be a second copy of that state machine, drifting.
 */
const NEXT_MOVE: Readonly<Record<string, RequestTransition>> = {
  Open: 'start',
  Assigned: 'start',
  InProgress: 'resolve',
  OnHold: 'start',
  Resolved: 'close',
};

interface TicketRow extends RequestListItem {
  readonly assigneeDisplay: string;
}

/**
 * The service desk queue.
 *
 * `ams-entity-grid` wraps `dx-data-grid` but does not expose DevExtreme's
 * master-detail row template — the wrapper exists so twelve list screens share
 * one cell vocabulary, and a master-detail row is a shape only this screen
 * needs, which would leak straight back into that shared vocabulary the moment
 * a second screen wanted a different one. So a row click sets the selected
 * ticket, and its action bar and history render in a panel beneath the grid
 * instead of inline inside the row: the same information the design's
 * expandable panel shows, without teaching the shared grid a per-screen concept.
 *
 * Every action is gated twice — once on the ticket's own state (there is no
 * "Close" button on a ticket that is still Open) and once on `request.assign`,
 * because an employee can raise and read tickets but only a technician moves
 * one through the queue.
 */
@Component({
  selector: 'ams-ticket-list-page',
  imports: [
    DatePipe,
    DxButtonModule,
    EmptyState,
    EntityGrid,
    PageHeader,
    SegmentedFilter,
    StatusChip,
    TicketFormDialog,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './ticket-list-page.html',
  styleUrl: './ticket-list-page.scss',
})
export class TicketListPage {
  private readonly desk = inject(ServiceDeskApi);
  private readonly refresh = inject(RefreshBus);
  private readonly session = inject(SessionService);
  private readonly toast = inject(ToastService);

  protected readonly columns = COLUMNS;

  protected readonly filters = ['All', 'Open only'];

  protected readonly filter = signal('All');

  protected readonly formOpen = signal(false);

  protected readonly selectedId = signal<number | null>(null);

  protected readonly canCreate = computed(() => this.session.has(Capabilities.requestCreate));

  protected readonly canAssign = computed(() => this.session.has(Capabilities.requestAssign));

  protected readonly list = rxResource({
    params: () => ({ openOnly: this.filter() === 'Open only', version: this.refresh.version() }),
    stream: ({ params }) => this.desk.list(params.openOnly),
  });

  protected readonly rows = computed<readonly TicketRow[]>(() =>
    (this.list.value() ?? []).map((ticket) => ({
      ...ticket,
      assigneeDisplay: ticket.assigneeName ?? 'Unassigned',
    })),
  );

  protected readonly countLabel = computed(() => {
    const count = this.list.value()?.length;

    // Null rather than "0": the badge sits beside an empty state that already
    // says there is nothing, and two ways of saying it reads as a fault.
    return count ? `${count}` : null;
  });

  /**
   * Which kind of nothing this is.
   *
   * "No tickets match this filter" in front of somebody who has not filtered
   * anything reads as a fault in the screen. On a fresh deployment it is the
   * first thing they see, and it tells them to go looking for a filter that is
   * not there.
   */
  protected readonly emptyText = computed(() =>
    this.filter() === 'All'
      ? 'No tickets raised yet.'
      : 'No open tickets. Switch to All to see the ones already closed.',
  );

  protected readonly selected = computed(
    () => this.rows().find((ticket) => ticket.id === this.selectedId()) ?? null,
  );

  private readonly historyResource = rxResource({
    params: () => ({ id: this.selectedId(), version: this.refresh.version() }),
    stream: ({ params }) => (params.id === null ? of([]) : this.desk.history(params.id)),
  });

  protected readonly history = computed<readonly RequestHistoryEntry[]>(
    () => this.historyResource.value() ?? [],
  );

  protected readonly nextStatus = computed(() => {
    const ticket = this.selected();
    return ticket ? (NEXT_MOVE[ticket.status] ?? null) : null;
  });

  protected select(ticket: TicketRow): void {
    this.selectedId.set(ticket.id);
  }

  protected assignToMe(): void {
    const ticket = this.selected();

    if (!ticket) {
      return;
    }

    const userId = this.session.userId();

    if (userId === null) {
      return;
    }

    this.desk.assign(ticket.id, userId).subscribe({
      next: () => {
        this.toast.success(`${ticket.requestNumber} assigned to you`);
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'That ticket could not be assigned.'),
    });
  }

  protected advance(): void {
    const ticket = this.selected();
    const next = this.nextStatus();

    if (!ticket || !next) {
      return;
    }

    this.desk.transition(ticket.id, next, null).subscribe({
      next: () => {
        this.toast.success(`${ticket.requestNumber} moved to ${next}`);
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'That ticket could not be moved.'),
    });
  }

  protected close(): void {
    const ticket = this.selected();

    if (!ticket) {
      return;
    }

    this.desk.transition(ticket.id, 'close', null).subscribe({
      next: () => {
        this.toast.success(`${ticket.requestNumber} closed`);
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'That ticket could not be closed.'),
    });
  }
}
