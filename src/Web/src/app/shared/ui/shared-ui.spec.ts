import { Component, signal } from '@angular/core';
import { describe, expect, it } from 'vitest';

import { render, text } from '../../testing/render';

import { ApprovalCard } from './approval-card';
import { AssetCard } from './asset-card';
import { ConfirmDialog } from './confirm-dialog';
import { EmptyState } from './empty-state';
import { EventTimeline } from './event-timeline';
import { KpiCard } from './kpi-card';
import { PageHeader } from './page-header';
import { PriorityDot } from './priority-dot';
import { QrCode } from './qr-code';
import { SegmentedFilter } from './segmented-filter';
import { StatusChip } from './status-chip';

/**
 * The shared vocabulary, one spec file.
 *
 * These are inputs-in, DOM-out — no clients, no session, nothing to stub. They
 * are also the components every screen depends on, so a break here is a break
 * everywhere, which is exactly the kind of thing worth a cheap test.
 *
 * Each is asserted on what a user would see rather than on a class name: a chip
 * that renders the right colour and the wrong word is still wrong.
 */
describe('StatusChip', () => {
  it('WithAStatus_RendersTheWord', async () => {
    const fixture = await render(StatusChip, { inputs: { status: 'In Stock' } });

    expect(text(fixture)).toContain('In Stock');
  });

  it('WithAnUnknownStatus_StillRendersIt', async () => {
    // A status the design never anticipated is a real possibility — the server
    // owns that list — and swallowing it would leave a blank cell.
    const fixture = await render(StatusChip, { inputs: { status: 'Awaiting Disposal' } });

    expect(text(fixture)).toContain('Awaiting Disposal');
  });
});

describe('PriorityDot', () => {
  it('WithShowLabel_RendersThePriorityWord', async () => {
    const fixture = await render(PriorityDot, { inputs: { priority: 'Critical' } });

    expect(text(fixture)).toContain('Critical');
  });

  it('WithoutShowLabel_RendersNoText', async () => {
    const fixture = await render(PriorityDot, { inputs: { priority: 'Critical', showLabel: false } });

    // The dot alone, for a grid cell where the column heading already says
    // what it is.
    expect(text(fixture)).toBe('');
  });
});

describe('EmptyState', () => {
  it('WithTitleOnly_RendersTheTitle', async () => {
    const fixture = await render(EmptyState, { inputs: { title: 'No assets' } });

    expect(text(fixture)).toContain('No assets');
  });

  it('WithAMessage_RendersBoth', async () => {
    const fixture = await render(EmptyState, { inputs: { title: 'No assets', message: 'Register one to get started.' } });

    const rendered = text(fixture);

    expect(rendered).toContain('No assets');
    expect(rendered).toContain('Register one to get started.');
  });
});

describe('PageHeader', () => {
  it('WithATitle_RendersIt', async () => {
    const fixture = await render(PageHeader, { inputs: { title: 'Assets' } });

    expect(text(fixture)).toContain('Assets');
  });

  it('WithACount_RendersItBesideTheTitle', async () => {
    const fixture = await render(PageHeader, { inputs: { title: 'Assets', count: '214' } });

    expect(text(fixture)).toContain('214');
  });

  it('WithNoCount_RendersNoStrayNumber', async () => {
    const fixture = await render(PageHeader, { inputs: { title: 'Assets' } });

    expect(text(fixture).trim()).toBe('Assets');
  });
});

describe('KpiCard', () => {
  it('WithValueAndLabel_RendersBoth', async () => {
    const fixture = await render(KpiCard, { inputs: { value: 214, label: 'Total assets', icon: 'M0 0h24v24H0z' } });

    const rendered = text(fixture);

    expect(rendered).toContain('214');
    expect(rendered).toContain('Total assets');
  });

  it('WithAPlaceholderValue_RendersIt', async () => {
    // The dashboard passes an em dash while a request is in flight, and a card
    // that dropped it would read as zero.
    const fixture = await render(KpiCard, { inputs: { value: '—', label: 'Total assets', icon: 'M0 0h24v24H0z' } });

    expect(text(fixture)).toContain('—');
  });
});

describe('AssetCard', () => {
  it('WithNameAndNumber_RendersBoth', async () => {
    const fixture = await render(AssetCard, { inputs: { name: 'Dell Latitude', number: 'LAP-0184' } });

    const rendered = text(fixture);

    expect(rendered).toContain('Dell Latitude');
    expect(rendered).toContain('LAP-0184');
  });
});

describe('ApprovalCard', () => {
  it('WithLabels_RendersBothActions', async () => {
    const fixture = await render(ApprovalCard, { inputs: { badge: 'Unregistered', primary: 'LT-0001', acceptLabel: 'Register', dismissLabel: 'Ignore' } });

    const rendered = text(fixture);

    expect(rendered).toContain('Register');
    expect(rendered).toContain('Ignore');
  });

  it('WithShowDismissOff_HidesTheSecondAction', async () => {
    const fixture = await render(ApprovalCard, { inputs: { badge: 'Pending', primary: 'LT-0001', dismissLabel: 'Reject', showDismiss: false } });

    // Offering a reject that does nothing is worse than offering nothing.
    expect(text(fixture)).not.toContain('Reject');
  });

  it('Accept_EmitsAccepted', async () => {
    const fixture = await render(ApprovalCard, { inputs: { badge: 'Pending', primary: 'LT-0001' } });

    let accepted = 0;

    fixture.componentInstance.accepted.subscribe(() => (accepted += 1));

    const button = [...(fixture.nativeElement as HTMLElement).querySelectorAll('dx-button')].find(
      (element) => (element.textContent ?? '').includes('Approve'),
    );

    (button as HTMLElement | undefined)?.click();
    fixture.detectChanges();

    expect(accepted).toBe(1);
  });
});

describe('EventTimeline', () => {
  it('WithEvents_RendersEachDescription', async () => {
    const fixture = await render(EventTimeline, {
      inputs: {
        events: [
          {
            id: 1,
            eventType: 'Created',
            description: 'Registered from discovery',
            eventOnUtc: '2026-07-01T10:00:00Z',
            performedBy: 'admin',
            employeeName: null,
            locationName: null,
          },
          {
            id: 2,
            eventType: 'Allocated',
            description: 'Allocated to Suresh',
            eventOnUtc: '2026-07-02T10:00:00Z',
            performedBy: 'admin',
            employeeName: 'Suresh',
            locationName: null,
          },
        ],
      },
    });

    const rendered = text(fixture);

    expect(rendered).toContain('Registered from discovery');
    expect(rendered).toContain('Allocated to Suresh');
  });

  it('WithNoEvents_RendersWithoutFailing', async () => {
    // An asset created a minute ago has one event or none, and the drawer
    // renders the timeline either way.
    const fixture = await render(EventTimeline, { inputs: { events: [] } });

    expect(fixture.nativeElement).toBeDefined();
  });
});

describe('QrCode', () => {
  it('WithAValue_LabelsItForAScreenReader', async () => {
    // jsdom has no canvas, so the drawing itself cannot run here. What can be
    // checked is that the component announces what it encodes rather than
    // leaving an unlabelled image — and that a failed render is swallowed
    // rather than taking the page down.
    const fixture = await render(QrCode, { inputs: { value: 'AMS-42' } });
    await fixture.whenStable();

    const labelled = (fixture.nativeElement as HTMLElement).querySelector('[aria-label]');

    expect(labelled?.getAttribute('aria-label')).toContain('AMS-42');
  });
});

describe('ConfirmDialog', () => {
  it('Confirm_EmitsConfirmedAndCloses', async () => {
    const fixture = await render(ConfirmDialog, {
      inputs: { title: 'Scrap this asset?', message: 'This cannot be undone.' },
    });

    fixture.componentInstance.visible.set(true);
    fixture.detectChanges();
    await fixture.whenStable();

    let confirmed = 0;

    fixture.componentInstance.confirmed.subscribe(() => (confirmed += 1));

    fixture.componentInstance['confirm']();
    fixture.detectChanges();

    expect(confirmed).toBe(1);

    // Closing on confirm is what stops a double-click sending two scraps.
    expect(fixture.componentInstance.visible()).toBe(false);
  });
});

/** A host, because `model.required` needs a binding to exist at all. */
@Component({
  imports: [SegmentedFilter],
  template: `<ams-segmented-filter [options]="options" [(value)]="chosen" />`,
})
class SegmentedHost {
  readonly options = ['All', 'In Stock', 'Allocated'];
  readonly chosen = signal('All');
}

describe('SegmentedFilter', () => {
  it('WithOptions_RendersEveryOne', async () => {
    const fixture = await render(SegmentedHost);

    const rendered = text(fixture);

    expect(rendered).toContain('All');
    expect(rendered).toContain('In Stock');
    expect(rendered).toContain('Allocated');
  });

  it('WithAChosenValue_StartsOnIt', async () => {
    const fixture = await render(SegmentedHost);

    expect(fixture.componentInstance.chosen()).toBe('All');
  });
});
