import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { DxToastModule } from 'devextreme-angular';

import { ToastService } from './core/ui/toast.service';

/**
 * The root. It holds two things: wherever the router is, and the single toast
 * host every screen reports through.
 *
 * The shell — topbar, nav, badges — is a routed component rather than part of
 * this one, because the login and MFA screens are full-bleed and must not
 * render a nav for a user who has not signed in yet.
 */
@Component({
  selector: 'ams-root',
  imports: [RouterOutlet, DxToastModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <router-outlet />

    <dx-toast
      [visible]="!!toast.message()"
      [message]="message()"
      [type]="type()"
      [displayTime]="2600"
      [width]="'auto'"
      position="bottom center"
      (onHiding)="toast.dismiss()"
    />
  `,
})
export class App {
  protected readonly toast = inject(ToastService);

  protected readonly message = computed(() => this.toast.message()?.text ?? '');

  protected readonly type = computed(() => {
    const kind = this.toast.message()?.kind;
    return kind === 'error' ? 'error' : kind === 'info' ? 'info' : 'success';
  });
}
