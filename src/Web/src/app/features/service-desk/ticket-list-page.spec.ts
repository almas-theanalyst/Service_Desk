import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { Capabilities } from '../../core/auth/capabilities';
import { gridData, render } from '../../testing/render';

import { TicketListPage } from './ticket-list-page';

const OPEN_TICKET = {
  id: 1,
  requestNumber: 'TKT-000123',
  kind: 'SupportTicket',
  subject: 'Laptop will not boot',
  status: 'Open',
  priority: 'High',
  assignedToName: null,
  requestedByName: 'Suresh Kumar',
  createdOnUtc: '2026-07-30T09:00:00Z',
};

const IN_PROGRESS = {
  ...OPEN_TICKET,
  id: 2,
  requestNumber: 'TKT-000124',
  status: 'InProgress',
  assignedToName: 'Anita R',
};

const RESOLVED = { ...OPEN_TICKET, id: 3, requestNumber: 'TKT-000125', status: 'Resolved' };

const AGENT = [Capabilities.requestView, Capabilities.requestCreate, Capabilities.requestAssign];

function api(rows: unknown[], extra: Record<string, unknown> = {}) {
  return { serviceDesk: { list: rows, history: [], categories: [], ...extra } };
}

describe('TicketListPage', () => {
  it('WithTickets_PutsThemInTheGrid', async () => {
    const fixture = await render(TicketListPage, {
      api: api([OPEN_TICKET, IN_PROGRESS]),
      capabilities: AGENT,
    });

    const rows = gridData<{ requestNumber: string }>(fixture);

    expect(rows.map((row) => row.requestNumber)).toEqual(['TKT-000123', 'TKT-000124']);
  });

  it('UnassignedTicket_ReadsAsUnassignedRatherThanBlank', async () => {
    const fixture = await render(TicketListPage, {
      api: api([OPEN_TICKET]),
      capabilities: AGENT,
    });

    // A blank cell looks like missing data; "Unassigned" is the fact.
    const rows = gridData<{ assigneeDisplay: string }>(fixture);

    expect(rows[0].assigneeDisplay.length).toBeGreaterThan(0);
  });

  it('Filter_AsksTheServerForOpenOnly', async () => {
    const list = vi.fn(() => of([OPEN_TICKET]));

    const fixture = await render(TicketListPage, {
      api: { serviceDesk: { list, history: [], categories: [] } },
      capabilities: AGENT,
    });

    expect(list).toHaveBeenLastCalledWith(false);

    fixture.componentInstance['filter'].set('Open only');
    fixture.detectChanges();
    await fixture.whenStable();

    // Filtered on the server, not in the grid: the closed backlog is the part
    // that grows without bound.
    expect(list).toHaveBeenLastCalledWith(true);
  });

  it('NextStatus_FromOpen_OffersStart', async () => {
    const fixture = await render(TicketListPage, {
      api: api([OPEN_TICKET]),
      capabilities: AGENT,
    });

    const component = fixture.componentInstance;

    component['select'](component['rows']()[0]);

    // Named after the endpoint that performs it, not the state it lands in —
    // the server owns which moves are legal from where.
    expect(component['nextStatus']()).toBe('start');
  });

  it('NextStatus_FromInProgress_OffersResolve', async () => {
    const fixture = await render(TicketListPage, {
      api: api([IN_PROGRESS]),
      capabilities: AGENT,
    });

    const component = fixture.componentInstance;

    component['select'](component['rows']()[0]);

    expect(component['nextStatus']()).toBe('resolve');
  });

  it('NextStatus_FromResolved_OffersClose', async () => {
    const fixture = await render(TicketListPage, {
      api: api([RESOLVED]),
      capabilities: AGENT,
    });

    const component = fixture.componentInstance;

    component['select'](component['rows']()[0]);

    expect(component['nextStatus']()).toBe('close');
  });

  it('Transition_SendsTheMoveForTheSelectedTicket', async () => {
    const transition = vi.fn(() => of(undefined));

    const fixture = await render(TicketListPage, {
      api: api([IN_PROGRESS], { transition }),
      capabilities: AGENT,
    });

    const component = fixture.componentInstance;

    component['select'](component['rows']()[0]);
    component['advance']();

    expect(transition).toHaveBeenCalledWith(2, 'resolve', null);
  });

  it('AssignToMe_SendsTheSignedInUserId', async () => {
    const assign = vi.fn(() => of(undefined));

    const fixture = await render(TicketListPage, {
      api: api([OPEN_TICKET], { assign }),
      capabilities: AGENT,
    });

    const component = fixture.componentInstance;

    component['select'](component['rows']()[0]);
    component['assignToMe']();

    // The id comes from the sign-in response rather than from parsing the JWT,
    // which would make the client depend on the token's internal shape.
    expect(assign).toHaveBeenCalledWith(1, 1);
  });

  it('WithoutAssignCapability_CannotAssign', async () => {
    const fixture = await render(TicketListPage, {
      api: api([OPEN_TICKET]),
      capabilities: [Capabilities.requestView],
    });

    expect(fixture.componentInstance['canAssign']()).toBe(false);
    expect(fixture.componentInstance['canCreate']()).toBe(false);
  });

  it('WithNoSelection_OffersNoTransition', async () => {
    const fixture = await render(TicketListPage, {
      api: api([OPEN_TICKET]),
      capabilities: AGENT,
    });

    expect(fixture.componentInstance['nextStatus']()).toBeNull();
  });

  it('CountLabel_WithNoTickets_IsNullRatherThanZero', async () => {
    const fixture = await render(TicketListPage, { api: api([]) });

    // The badge sits beside an empty state that already says there is nothing.
    // Two ways of saying it reads as a fault rather than as a quiet day.
    expect(fixture.componentInstance['countLabel']()).toBeNull();
  });

  it('EmptyText_WithNoFilterApplied_DoesNotBlameAFilter', async () => {
    const fixture = await render(TicketListPage, { api: api([]) });

    // On a fresh deployment this is the first thing anybody sees. "No tickets
    // match this filter" sends them looking for a filter they never set.
    expect(fixture.componentInstance['emptyText']()).toBe('No tickets raised yet.');
  });

  it('EmptyText_WhenFilteredToOpen_SaysWhereTheOthersWent', async () => {
    const fixture = await render(TicketListPage, { api: api([]) });

    fixture.componentInstance['filter'].set('Open only');

    // A closed-ticket backlog is invisible behind this filter, and somebody who
    // knows they raised one needs to be told where it went.
    expect(fixture.componentInstance['emptyText']()).toContain('All');
  });
});
