import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/**
 * Priority as a dot plus its word.
 *
 * The dot never appears alone by default. Four steps of red are not four
 * distinguishable colours to a colour-blind reader, and a grid where urgency is
 * encoded only in hue is a grid where urgency is invisible to some of the people
 * using it.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'ams-priority-dot',
  template: `
    <span class="dot"></span>
    @if (showLabel()) {
      <span class="label">{{ priority() }}</span>
    }
  `,
  host: {
    class: 'wrap',
    '[style.--ams-priority-tone]': 'tone()',
  },
  styles: `
    .wrap {
      display: inline-flex;
      align-items: center;
      gap: 0.375rem;
    }

    .dot {
      width: 0.5rem;
      height: 0.5rem;
      border-radius: var(--ams-pill);
      background: var(--ams-priority-tone);
      flex: none;
    }

    .label {
      font-size: 0.71875rem;
      color: var(--ams-ink-dim);
    }
  `,
})
export class PriorityDot {
  readonly priority = input.required<string>();

  readonly showLabel = input(true);

  protected readonly tone = computed(() => {
    switch (this.priority()) {
      case 'Critical':
        return 'var(--ams-priority-critical)';
      case 'High':
        return 'var(--ams-priority-high)';
      case 'Medium':
        return 'var(--ams-priority-medium)';
      default:
        return 'var(--ams-priority-low)';
    }
  });
}
