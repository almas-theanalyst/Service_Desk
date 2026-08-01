import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input } from '@angular/core';

import type { AssetEventItem } from '../../core/api/models';

import { EmptyState } from './empty-state';

/**
 * The asset event stream, newest first.
 *
 * Append-only and never edited, which is why this component has no actions on a
 * row: a timeline that can be corrected is a timeline that can disagree with the
 * row it describes, and that is worse than no timeline because it is believed.
 *
 * Reused on the asset drawer and the ticket detail — the same shape answers
 * "what has happened to this thing" in both places.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'ams-event-timeline',
  imports: [DatePipe, EmptyState],
  template: `
    @if (events().length === 0) {
      <ams-empty-state title="Nothing recorded yet" message="Events appear here as the asset moves." />
    } @else {
      <ol class="timeline">
        @for (event of events(); track $index) {
          <li class="event">
            <span class="marker"></span>
            <span class="rail"></span>
            <span class="text">{{ event.description }}</span>
            <span class="when">{{ event.eventOnUtc | date: 'd MMM' }}</span>
          </li>
        }
      </ol>
    }
  `,
  styles: `
    .timeline {
      list-style: none;
      margin: 0;
      padding: 0;
      display: flex;
      flex-direction: column;
    }

    .event {
      display: flex;
      gap: 0.6875rem;
      position: relative;
      padding-bottom: 0.875rem;
    }

    .event:last-child .rail {
      display: none;
    }

    .marker {
      width: 0.5625rem;
      height: 0.5625rem;
      border-radius: var(--ams-pill);
      background: var(--ams-surface);
      border: 0.15625rem solid var(--ams-brand);
      margin-top: 0.1875rem;
      flex: none;
      z-index: 1;
    }

    .rail {
      position: absolute;
      left: 0.25rem;
      top: 0.875rem;
      bottom: 0;
      width: 0.09375rem;
      background: var(--ams-hairline);
    }

    .text {
      flex: 1;
      font-size: 0.75rem;
      color: var(--ams-ink-soft);
      line-height: 1.45;
    }

    .when {
      font-size: 0.65625rem;
      color: var(--ams-faint);
      flex: none;
      font-family: var(--ams-font-mono);
    }
  `,
})
export class EventTimeline {
  readonly events = input.required<readonly AssetEventItem[]>();
}
