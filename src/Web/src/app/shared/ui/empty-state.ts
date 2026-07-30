import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/**
 * What a list says when it has nothing to say.
 *
 * Shared because the failure mode it prevents is specific: a blank card is
 * indistinguishable from a card that is still loading and from one whose request
 * failed, and a user faced with all three looking identical concludes the screen
 * is broken. Naming the emptiness is the whole point.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'ams-empty-state',
  template: `
    <div class="title">{{ title() }}</div>
    @if (message(); as text) {
      <div class="message">{{ text }}</div>
    }
    <ng-content />
  `,
  host: { class: 'empty' },
  styles: `
    .empty {
      display: flex;
      flex-direction: column;
      align-items: center;
      gap: 0.375rem;
      padding: 2.25rem 1.25rem;
      text-align: center;
    }

    .title {
      font-family: var(--ams-font-display);
      font-size: 0.875rem;
      font-weight: 700;
      color: var(--ams-ink);
    }

    .message {
      font-size: 0.78125rem;
      color: var(--ams-muted);
      max-width: 26rem;
      line-height: 1.5;
    }
  `,
})
export class EmptyState {
  readonly title = input.required<string>();

  readonly message = input<string | null>(null);
}
