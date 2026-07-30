import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { DxButtonModule, DxTextBoxModule } from 'devextreme-angular';

import { IdentityApi } from '../../core/api/api.contracts';
import { ToastService } from '../../core/ui/toast.service';
import { PageHeader } from '../../shared/ui/page-header';
import { QrCode } from '../../shared/ui/qr-code';

/**
 * Two-factor enrollment, in the two steps the server enforces.
 *
 * The secret is issued and stored, but MFA is **not enabled** until the user
 * proves they can produce a code from it. Enabling on generation locks out
 * everyone whose QR scan silently failed — and locking a user out of an asset
 * register is a support call, not a security win.
 *
 * The recovery codes are shown once, after confirmation, with the reason they
 * are shown once stated on screen. A user who does not know they will never see
 * them again does not write them down.
 */
@Component({
  selector: 'ams-mfa-enrollment-page',
  imports: [DxButtonModule, DxTextBoxModule, PageHeader, QrCode],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ams-page-header title="Two-factor authentication" />

    <div class="layout">
      @if (recoveryCodes(); as codes) {
        <section class="card">
          <h2 class="card__title ams-display">Two-factor is on</h2>
          <p class="card__body">
            Save these recovery codes somewhere safe. Each one works once, and they are the only way
            back in if you lose the device. They are shown now and never again.
          </p>

          <ul class="codes">
            @for (code of codes; track code) {
              <li class="ams-mono">{{ code }}</li>
            }
          </ul>
        </section>
      } @else {
        <section class="card">
          <h2 class="card__title ams-display">1. Scan this code</h2>
          <p class="card__body">
            Open your authenticator app and scan the code below, or enter the key by hand.
          </p>

          @if (enrollment(); as detail) {
            <div class="scan">
              <ams-qr-code [value]="detail.provisioningUri" [size]="168" />

              <div class="secret">
                <span class="secret__label">Setup key</span>
                <span class="secret__value ams-mono">{{ detail.secret }}</span>
              </div>
            </div>
          } @else {
            <dx-button
              type="default"
              stylingMode="contained"
              [text]="busy() ? 'Preparing…' : 'Start setup'"
              [disabled]="busy()"
              (onClick)="start()"
            />
          }
        </section>

        <section class="card" [class.card--muted]="!enrollment()">
          <h2 class="card__title ams-display">2. Confirm the code</h2>
          <p class="card__body">
            Enter the six digits the app is showing now. Nothing is enabled until this matches.
          </p>

          <div class="confirm">
            <dx-text-box
              class="code"
              [value]="code()"
              (valueChange)="code.set($event)"
              valueChangeEvent="input"
              mode="tel"
              maxLength="6"
              placeholder="000000"
              [disabled]="!enrollment() || busy()"
              [inputAttr]="{ autocomplete: 'one-time-code', 'aria-label': 'Authentication code' }"
              (onEnterKey)="confirm()"
            />

            <dx-button
              type="default"
              stylingMode="contained"
              text="Turn on"
              [disabled]="!enrollment() || busy()"
              (onClick)="confirm()"
            />
          </div>

          @if (error(); as message) {
            <p class="error" role="alert">{{ message }}</p>
          }
        </section>
      }
    </div>
  `,
  styles: `
    .layout {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(21.25rem, 1fr));
      gap: 0.875rem;
      max-width: 56rem;
    }

    .card {
      background: var(--ams-surface);
      border: 0.0625rem solid var(--ams-line);
      border-radius: var(--ams-radius);
      padding: 1.125rem 1.25rem 1.375rem;
      animation: ams-fade-up 0.35s both;
    }

    .card--muted {
      opacity: 0.55;
    }

    .card__title {
      margin: 0 0 0.375rem;
      font-size: 0.875rem;
    }

    .card__body {
      margin: 0 0 1rem;
      font-size: 0.78125rem;
      color: var(--ams-muted);
      line-height: 1.6;
    }

    .scan {
      display: flex;
      align-items: center;
      gap: 1.125rem;
      flex-wrap: wrap;
    }

    .secret {
      display: flex;
      flex-direction: column;
      gap: 0.25rem;
    }

    .secret__label {
      font-size: 0.625rem;
      font-weight: 700;
      letter-spacing: 0.07em;
      text-transform: uppercase;
      color: var(--ams-muted);
    }

    .secret__value {
      font-size: 0.875rem;
      font-weight: 600;
      letter-spacing: 0.08em;
    }

    .confirm {
      display: flex;
      gap: 0.5rem;
      align-items: center;
    }

    ::ng-deep .code .dx-texteditor-input {
      font-family: var(--ams-font-mono);
      font-size: 1rem;
      letter-spacing: 0.3em;
    }

    .codes {
      list-style: none;
      margin: 0;
      padding: 0;
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(7rem, 1fr));
      gap: 0.5rem;
    }

    .codes li {
      background: var(--ams-surface-alt);
      border: 0.0625rem solid var(--ams-line);
      border-radius: var(--ams-radius-sm);
      padding: 0.5rem 0.625rem;
      font-size: 0.8125rem;
      font-weight: 600;
      text-align: center;
    }

    .error {
      margin: 0.75rem 0 0;
      font-size: 0.75rem;
      font-weight: 600;
      color: var(--ams-danger);
    }
  `,
})
export class MfaEnrollmentPage {
  private readonly identity = inject(IdentityApi);
  private readonly toast = inject(ToastService);

  protected readonly enrollment = signal<{ secret: string; provisioningUri: string } | null>(null);
  protected readonly recoveryCodes = signal<readonly string[] | null>(null);
  protected readonly code = signal('');
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly ready = computed(() => this.enrollment() !== null);

  protected start(): void {
    this.busy.set(true);
    this.error.set(null);

    this.identity.enrollMfa().subscribe({
      next: (response) => {
        this.busy.set(false);
        this.enrollment.set({ secret: response.secret, provisioningUri: response.provisioningUri });
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.toast.failure(error, 'Setup could not be started.');
      },
    });
  }

  protected confirm(): void {
    if (this.code().trim().length < 6) {
      this.error.set('Enter the six-digit code from your authenticator.');
      return;
    }

    this.busy.set(true);
    this.error.set(null);

    this.identity.confirmMfa({ code: this.code().trim() }).subscribe({
      next: (response) => {
        this.busy.set(false);
        this.recoveryCodes.set(response.codes);
        this.toast.success('Two-factor authentication is on.');
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(
          error instanceof Error && error.message ? error.message : 'That code did not match.',
        );
      },
    });
  }
}
