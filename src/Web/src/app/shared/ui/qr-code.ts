import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  effect,
  input,
  viewChild,
} from '@angular/core';
import { toCanvas } from 'qrcode';

/**
 * A real QR code, not a decorative grid.
 *
 * It matters twice: the MFA enrollment code has to be scannable by an
 * authenticator app or the whole flow is theatre, and a printed asset label has
 * to survive being read by a phone camera in a stockroom. A placeholder pattern
 * would look right in review and fail in both places.
 *
 * Rendered to a canvas so the label sheet prints at the printer's resolution
 * rather than at the screen's.
 */
@Component({
  selector: 'ams-qr-code',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<canvas #surface [attr.aria-label]="'QR code for ' + value()"></canvas>`,
  styles: `
    :host {
      display: inline-flex;
    }

    canvas {
      display: block;
      border-radius: var(--ams-radius-sm);
    }
  `,
})
export class QrCode {
  readonly value = input.required<string>();

  readonly size = input(148);

  private readonly surface = viewChild.required<ElementRef<HTMLCanvasElement>>('surface');

  constructor() {
    effect(() => {
      const canvas = this.surface().nativeElement;

      // Errors are swallowed rather than thrown: a label that fails to render is
      // a missing picture, not a reason to take the screen down.
      void toCanvas(canvas, this.value(), {
        width: this.size(),
        margin: 1,
        errorCorrectionLevel: 'M',
        color: { dark: '#191817ff', light: '#ffffffff' },
      }).catch(() => undefined);
    });
  }
}
