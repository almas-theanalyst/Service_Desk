import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { DxButtonModule } from 'devextreme-angular';
import { DxTemplateModule } from 'devextreme-angular/core';

/**
 * One dashboard figure, and the screen it leads to.
 *
 * The whole card is a `dx-button` with a content template rather than a clickable
 * `div`. That is not pedantry about the control-library rule: a div with a click
 * handler is unreachable by keyboard and announces nothing to a screen reader,
 * and a KPI that only mouse users can follow is a KPI half the point of.
 *
 * `tone` exists because two of the five figures on the dashboard are warnings —
 * open tickets and expiring contracts — and rendering them in the same ink as
 * "active assets" buries the only two numbers that need acting on.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'ams-kpi-card',
  imports: [DxButtonModule, DxTemplateModule],
  template: `
    <dx-button
      class="card"
      stylingMode="text"
      width="100%"
      height="100%"
      [elementAttr]="{ 'aria-label': label() }"
      (onClick)="activated.emit()"
    >
      <div *dxTemplate="let data of 'content'" class="body">
        <div class="head">
          <span class="icon">
            <svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor"
                 stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">
              <path [attr.d]="icon()"></path>
            </svg>
          </span>
          <span class="arrow">&rarr;</span>
        </div>
        <div class="value ams-display" [class.value--alert]="tone() !== 'ink'">{{ value() }}</div>
        <div class="label">{{ label() }}</div>
      </div>
    </dx-button>
  `,
  host: {
    class: 'host',
    '[style.--tone-colour]': 'toneColour()',
    '[style.animation-delay.s]': 'index() * 0.05',
  },
  styles: `
    .host {
      display: block;
      animation: ams-fade-up 0.35s both;
    }

    .card {
      display: block;
      background: var(--ams-surface);
      border: 0.0625rem solid var(--ams-line);
      border-radius: var(--ams-radius);
      transition:
        transform 0.12s,
        box-shadow 0.12s;
    }

    .card:hover {
      transform: translateY(-0.125rem);
      box-shadow: var(--ams-shadow-card);
    }

    .body {
      padding: 1rem 1.0625rem;
      text-align: left;
    }

    .head {
      display: flex;
      justify-content: space-between;
      align-items: flex-start;
      margin-bottom: 0.75rem;
    }

    .icon {
      width: 1.875rem;
      height: 1.875rem;
      border-radius: 0.5625rem;
      background: var(--ams-brand-wash);
      color: var(--ams-brand);
      display: flex;
      align-items: center;
      justify-content: center;
    }

    .arrow {
      color: var(--ams-faint);
      font-size: 0.8125rem;
    }

    .value {
      font-size: 1.625rem;
      line-height: 1;
      color: var(--ams-ink);
    }

    .value--alert {
      color: var(--tone-colour);
    }

    .label {
      font-size: 0.71875rem;
      font-weight: 500;
      color: var(--ams-muted);
      margin-top: 0.3125rem;
    }
  `,
})
export class KpiCard {
  readonly value = input.required<string | number>();

  readonly label = input.required<string>();

  /** 24-box SVG path. */
  readonly icon = input.required<string>();

  readonly tone = input<'ink' | 'brand' | 'warn'>('ink');

  /** Position in the row, so the grid staggers in rather than snapping. */
  readonly index = input(0);

  readonly activated = output<void>();

  protected readonly toneColour = computed(() =>
    this.tone() === 'warn' ? 'var(--ams-warn)' : 'var(--ams-brand)',
  );
}
