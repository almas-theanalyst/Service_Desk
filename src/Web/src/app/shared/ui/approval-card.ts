import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { DxButtonModule } from 'devextreme-angular';

/**
 * A thing waiting on a decision, with the decision attached.
 *
 * It sits above the register it belongs to rather than inside it, because an
 * approval buried as one row among forty is an approval nobody makes. Used by
 * pending allocations and by unregistered devices — different modules, same
 * shape: here is something, here is why you are seeing it, accept or dismiss.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'ams-approval-card',
  imports: [DxButtonModule],
  template: `
    <span class="badge">{{ badge() }}</span>

    <span class="body">
      <span class="primary">{{ primary() }}</span>
      @if (secondary(); as text) {
        <span class="secondary">{{ text }}</span>
      }
    </span>

    <dx-button
      class="accept"
      stylingMode="contained"
      type="default"
      [text]="acceptLabel()"
      (onClick)="accepted.emit()"
    />

    @if (showDismiss()) {
      <dx-button
        stylingMode="outlined"
        [text]="dismissLabel()"
        (onClick)="dismissed.emit()"
      />
    }
  `,
  host: { class: 'card' },
  styles: `
    .card {
      display: flex;
      align-items: center;
      gap: 0.8125rem;
      background: linear-gradient(120deg, var(--ams-brand-wash), var(--ams-surface) 55%);
      border: 0.0625rem solid var(--ams-brand-edge);
      border-radius: 0.875rem;
      padding: 0.8125rem 1.0625rem;
      flex-wrap: wrap;
      animation: ams-fade-up 0.3s both;
    }

    .badge {
      font-size: 0.625rem;
      font-weight: 700;
      letter-spacing: 0.07em;
      text-transform: uppercase;
      color: var(--ams-brand);
      background: var(--ams-surface);
      border: 0.0625rem solid var(--ams-brand-edge);
      padding: 0.1875rem 0.5625rem;
      border-radius: var(--ams-pill);
      flex: none;
    }

    .body {
      flex: 1;
      min-width: 12.5rem;
      display: flex;
      flex-direction: column;
      gap: 0.125rem;
    }

    .primary {
      font-size: 0.8125rem;
      font-weight: 600;
      color: var(--ams-ink);
    }

    .secondary {
      font-size: 0.71875rem;
      color: var(--ams-muted);
    }
  `,
})
export class ApprovalCard {
  /** The word in the pill — "Approval", "Unregistered". */
  readonly badge = input.required<string>();

  readonly primary = input.required<string>();

  readonly secondary = input<string | null>(null);

  readonly acceptLabel = input('Approve');

  readonly dismissLabel = input('Reject');

  readonly showDismiss = input(true);

  readonly accepted = output<void>();

  readonly dismissed = output<void>();
}
