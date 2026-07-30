import { ChangeDetectionStrategy, Component, computed, input, model } from '@angular/core';
import { DxButtonGroupModule } from 'devextreme-angular';

/**
 * The pill row above a list — All / In Stock / Allocated, or the four
 * organization tabs, or the six custom-field categories.
 *
 * `dx-button-group` rather than a row of styled spans: it is one roving-tabindex
 * widget with a single selected value, which is what a segmented choice actually
 * is. A row of independently focusable spans makes the user tab through five
 * things to reach the sixth and tells assistive technology nothing about which
 * is chosen.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'ams-segmented-filter',
  imports: [DxButtonGroupModule],
  template: `
    <dx-button-group
      class="group"
      keyExpr="value"
      stylingMode="text"
      selectionMode="single"
      [items]="items()"
      [selectedItemKeys]="[value()]"
      (onItemClick)="value.set($any($event.itemData).value)"
    />
  `,
  styles: `
    :host {
      display: inline-block;
    }

    .group {
      background: var(--ams-surface-sunken);
      border-radius: var(--ams-pill);
      padding: 0.1875rem;
    }

    ::ng-deep .group .dx-buttongroup-item.dx-button {
      border-radius: var(--ams-pill);
      border: none;
      font-size: 0.71875rem;
      font-weight: 600;
    }

    ::ng-deep .group .dx-buttongroup-item.dx-button.dx-item-selected {
      background: var(--ams-surface);
      box-shadow: 0 0.0625rem 0.25rem rgb(25 24 23 / 12%);
    }
  `,
})
export class SegmentedFilter {
  readonly options = input.required<readonly string[]>();

  readonly value = model.required<string>();

  protected readonly items = computed(() =>
    this.options().map((option) => ({ value: option, text: option })),
  );
}
