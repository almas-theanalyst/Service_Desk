import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/**
 * One asset as a card: what it is, its number, one line of supporting detail,
 * and whatever the screen wants to offer for it.
 *
 * The actions are projected rather than declared here because they differ by
 * who is looking — an employee sees "request return", an administrator sees
 * "allocate" — and a component that took a list of action labels would end up
 * re-deciding permissions it cannot see.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'ams-asset-card',
  template: `
    <div class="head">
      <span class="name ams-display">{{ name() }}</span>
      <span class="number ams-mono">{{ number() }}</span>
    </div>

    @if (meta(); as text) {
      <div class="meta">{{ text }}</div>
    }

    <div class="card__actions">
      <ng-content />
    </div>
  `,
  host: { class: 'card' },
  styles: `
    .card {
      display: block;
      background: var(--ams-surface);
      border: 0.0625rem solid var(--ams-line);
      border-radius: var(--ams-radius);
      padding: 1.125rem 1.25rem;
      animation: ams-fade-up 0.35s both;
    }

    .head {
      display: flex;
      justify-content: space-between;
      align-items: baseline;
      gap: 0.75rem;
      margin-bottom: 0.1875rem;
    }

    .name {
      font-size: 0.9375rem;
    }

    .number {
      font-size: 0.65625rem;
      color: var(--ams-faint);
      flex: none;
    }

    .meta {
      font-size: 0.75rem;
      color: var(--ams-muted);
      margin-bottom: 0.875rem;
    }

    .card__actions {
      display: flex;
      gap: 0.5rem;
      flex-wrap: wrap;
    }
  `,
})
export class AssetCard {
  readonly name = input.required<string>();

  readonly number = input.required<string>();

  /** One line: category, serial, location — assembled by the caller. */
  readonly meta = input<string | null>(null);
}
