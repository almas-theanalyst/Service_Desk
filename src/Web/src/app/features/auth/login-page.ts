import { ChangeDetectionStrategy, Component, inject, isDevMode, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { DxButtonModule, DxTextBoxModule } from 'devextreme-angular';

import { IdentityApi } from '../../core/api/api.contracts';
import type { SignInResponse } from '../../core/api/models';
import { SessionService } from '../../core/auth/session.service';
import { failureMessage, ToastService } from '../../core/ui/toast.service';

/**
 * Sign in, and the second factor when the account carries one.
 *
 * One component, two steps, because they are one conversation: the challenge
 * token returned by the password step is only useful at the verify endpoint and
 * only for a few minutes, so navigating away from it means starting over. The
 * step is state, not a route.
 *
 * The challenge token is deliberately never handed to `SessionService`. It has
 * its own audience (`ams-mfa-challenge`) and the bearer middleware rejects it
 * everywhere else — storing it as a session would produce an app that looks
 * signed in and 401s on every screen.
 */
@Component({
  selector: 'ams-login-page',
  imports: [DxButtonModule, DxTextBoxModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './login-page.html',
  styleUrl: './login-page.scss',
})
export class LoginPage {
  private readonly identity = inject(IdentityApi);
  private readonly session = inject(SessionService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly toast = inject(ToastService);

  protected readonly username = signal('');
  protected readonly password = signal('');
  protected readonly code = signal('');

  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  /** Non-null once the password step has succeeded and MFA is outstanding. */
  protected readonly challengeToken = signal<string | null>(null);

  /**
   * The seeded development account, offered as one click.
   *
   * `isDevMode()` is false in any production build, so the shortcut is not on
   * the sign-in screen anybody outside a dev machine ever sees. It is gated on
   * that rather than on the environment files under src/environments: those are
   * scaffolding nothing imports and angular.json has no fileReplacements entry
   * to swap them, so a guard written against them would read as protection and
   * be none.
   *
   * The credentials themselves are not a secret being leaked here. The API
   * seeds this account only in Development and the password is a literal in
   * IdentitySeeder for the same stated reason: something obviously fake is not
   * a password anybody carries into production by accident.
   */
  protected readonly devMode = isDevMode();

  protected readonly devUsername = 'admin';

  private readonly devPassword = 'development-only';

  /**
   * Fills both fields and signs in.
   *
   * Filling and submitting together rather than only prefilling on load: the
   * browser's own autofill overwrites prefilled values on this page — it put a
   * saved username over the seeded one and the sign-in came back 401 — and a
   * shortcut that silently loses to the password manager is worse than none.
   */
  protected signInAsDeveloper(): void {
    this.username.set(this.devUsername);
    this.password.set(this.devPassword);
    this.submitCredentials();
  }

  protected submitCredentials(): void {
    if (!this.username().trim() || !this.password()) {
      this.error.set('Enter your username and password.');
      return;
    }

    this.busy.set(true);
    this.error.set(null);

    this.identity
      .signIn({ username: this.username().trim(), password: this.password() })
      .subscribe({
        next: (response) => {
          this.busy.set(false);

          if (response.mfaRequired && response.challengeToken) {
            this.challengeToken.set(response.challengeToken);
            return;
          }

          this.complete(response);
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.error.set(this.describe(error, 'Those credentials were not recognised.'));
        },
      });
  }

  protected submitCode(): void {
    const challengeToken = this.challengeToken();

    if (!challengeToken) {
      return;
    }

    if (this.code().trim().length < 6) {
      this.error.set('Enter the six-digit code from your authenticator.');
      return;
    }

    this.busy.set(true);
    this.error.set(null);

    this.identity.verifyMfa({ challengeToken, code: this.code().trim() }).subscribe({
      next: (response) => {
        this.busy.set(false);
        this.complete(response);
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(this.describe(error, 'That code was not accepted.'));
      },
    });
  }

  /** Back to the password step, clearing the challenge rather than reusing it. */
  protected startOver(): void {
    this.challengeToken.set(null);
    this.code.set('');
    this.error.set(null);
    this.password.set('');
  }

  private complete(response: SignInResponse): void {
    this.session.signIn(response);
    this.toast.success(`Signed in as ${response.displayName}`);

    const returnUrl = this.route.snapshot.queryParamMap.get('returnUrl');
    void this.router.navigateByUrl(returnUrl && returnUrl !== '/login' ? returnUrl : '/');
  }

  private describe(error: unknown, fallback: string): string {
    return failureMessage(error, fallback);
  }
}
