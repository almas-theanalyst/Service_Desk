import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/**
 * The title line every screen starts with: heading, an optional count beside it,
 * and a slot for the screen's actions.
 *
 * Shared so the count is always the same weight and the same distance from the
 * title. On the design's twelve list screens that consistency is most of what
 * makes them read as one product.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'ams-page-header',
  template: `
    <h1 class="title ams-display">
      {{ title() }}
      @if (badge(); as value) {
        <span class="count">{{ value }}</span>
      }
    </h1>
    <ng-content />
  `,
  host: { class: 'header' },
  styles: `
    .header {
      display: flex;
      align-items: center;
      gap: 0.75rem;
      margin-bottom: 0.875rem;
      flex-wrap: wrap;
    }

    .title {
      margin: 0;
      font-size: 1.375rem;
      flex: 1;
      min-width: 12rem;
    }

    .count {
      font-size: 0.8125rem;
      font-weight: 600;
      color: var(--ams-faint);
      margin-left: 0.375rem;
    }
  `,
})
export class PageHeader {
  readonly title = input.required<string>();

  /** Pre-formatted by the caller — "12", "3 open", "5 verified". */
  readonly count = input<string | null>(null);

  /**
   * The count, unless it is none.
   *
   * A badge reading "0" sits beside an empty state that already says there is
   * nothing, and saying it twice reads as a fault rather than as a quiet day.
   * Decided here rather than by each screen: three of the twelve had worked it
   * out for themselves and the other nine had not.
   */
  protected readonly badge = computed(() => {
    const value = this.count()?.trim();

    return value && !/^0(\s|$)/.test(value) ? value : null;
  });
}
