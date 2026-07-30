import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/**
 * Every status word in AMS, in one place.
 *
 * The map is here rather than on each screen because the same word appears on
 * five of them: an allocation that is `Active` and a movement that is `Received`
 * are both "this is fine", and if two screens pick their own green the user
 * learns nothing from the colour. Anything unmapped renders neutral rather than
 * guessing — a status nobody has classified is not an emergency.
 */
type Tone = 'ok' | 'warn' | 'danger' | 'neutral';

const TONES: Readonly<Record<string, Tone>> = {
  // Assets
  'In Stock': 'ok',
  Allocated: 'danger',
  'Under Repair': 'warn',
  Scrapped: 'neutral',

  // Allocations
  Active: 'ok',
  Pending: 'danger',
  ReturnRequested: 'warn',
  Returned: 'neutral',
  Rejected: 'neutral',
  Overdue: 'danger',

  // Movements
  InTransit: 'warn',
  Received: 'ok',
  Cancelled: 'neutral',

  // Transfers
  Requested: 'danger',
  Approved: 'warn',
  Completed: 'ok',

  // Service desk
  Open: 'danger',
  Assigned: 'warn',
  InProgress: 'warn',
  OnHold: 'warn',
  Resolved: 'ok',
  Closed: 'neutral',

  // Acknowledgements
  NotGenerated: 'danger',
  PendingSignature: 'warn',
  PendingManagerApproval: 'warn',

  // Verification conditions
  Good: 'ok',
  Repair: 'warn',
  Scrap: 'danger',
  Missing: 'danger',

  // Sync
  Success: 'ok',
  Failed: 'danger',
};

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'ams-status-chip',
  template: `
    @if (dot()) {
      <span class="chip__dot"></span>
    }
    <span class="chip__text">{{ label() }}</span>
  `,
  host: {
    class: 'chip',
    '[class.chip--ok]': 'tone() === "ok"',
    '[class.chip--warn]': 'tone() === "warn"',
    '[class.chip--danger]': 'tone() === "danger"',
    '[class.chip--neutral]': 'tone() === "neutral"',
    '[class.chip--bare]': 'bare()',
  },
  styles: `
    .chip {
      display: inline-flex;
      align-items: center;
      gap: 0.375rem;
      padding: 0.1875rem 0.625rem;
      border-radius: var(--ams-pill);
      font-size: 0.65625rem;
      font-weight: 600;
      line-height: 1.4;
      white-space: nowrap;
    }

    .chip--bare {
      padding: 0;
      background: transparent !important;
    }

    .chip__dot {
      width: 0.4375rem;
      height: 0.4375rem;
      border-radius: var(--ams-pill);
      background: currentcolor;
      flex: none;
    }

    .chip--ok {
      color: var(--ams-ok);
      background: var(--ams-ok-soft);
    }

    .chip--warn {
      color: var(--ams-warn);
      background: var(--ams-warn-soft);
    }

    .chip--danger {
      color: var(--ams-danger);
      background: var(--ams-danger-soft);
    }

    .chip--neutral {
      color: var(--ams-neutral);
      background: var(--ams-neutral-soft);
    }
  `,
})
export class StatusChip {
  readonly status = input.required<string>();

  /** Leading dot, for grids where the pill background is too heavy. */
  readonly dot = input(false);

  /** Drops the pill entirely — colour and text only. */
  readonly bare = input(false);

  /** Overrides the rendered text without changing which tone is picked. */
  readonly text = input<string | null>(null);

  protected readonly tone = computed<Tone>(() => TONES[this.status()] ?? 'neutral');

  /** `PendingManagerApproval` reads as three words to everyone but a database. */
  protected readonly label = computed(
    () => this.text() ?? this.status().replace(/([a-z])([A-Z])/g, '$1 $2'),
  );
}
