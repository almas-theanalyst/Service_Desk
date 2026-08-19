import { computed, inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { AuthApi } from './auth.api';
import type { Session, SignInResponse, VerifyMfaCodeResponse } from './auth.models';

const SESSION_KEY = 'ams.session';
const CAPABILITY_CLAIM = 'ams:cap';
const EMPLOYEE_CLAIM = 'ams:eid';
const BRANCH_CLAIM = 'ams:branch';
const ALL_BRANCHES_CLAIM = 'ams:all-branches';

function readClaims(accessToken: string | undefined): Record<string, unknown> {
  if (!accessToken) {
    return {};
  }

  try {
    const payload = accessToken.split('.')[1];
    if (!payload) {
      return {};
    }

    const normalized = payload.replace(/-/g, '+').replace(/_/g, '/');
    return JSON.parse(atob(normalized.padEnd(Math.ceil(normalized.length / 4) * 4, '='))) as Record<
      string,
      unknown
    >;
  } catch {
    return {};
  }
}

function readCapabilities(accessToken: string | undefined): readonly string[] {
  const value = readClaims(accessToken)[CAPABILITY_CLAIM];
  if (typeof value === 'string') {
    return [value];
  }

  return Array.isArray(value)
    ? value.filter((item): item is string => typeof item === 'string')
    : [];
}

function readNumberClaim(accessToken: string | undefined, claim: string): number | null {
  const value = readClaims(accessToken)[claim];
  const parsed = typeof value === 'number' ? value : Number(value);
  return Number.isInteger(parsed) && parsed > 0 ? parsed : null;
}

function readNumberClaims(accessToken: string | undefined, claim: string): readonly number[] {
  const value = readClaims(accessToken)[claim];
  const values = Array.isArray(value) ? value : value === undefined ? [] : [value];
  return values
    .map((item) => (typeof item === 'number' ? item : Number(item)))
    .filter((item) => Number.isInteger(item) && item > 0);
}

function load(): Session | null {
  try {
    const raw = sessionStorage.getItem(SESSION_KEY);
    if (raw === null) {
      return null;
    }
    const parsed = JSON.parse(raw) as Session;
    return typeof parsed.accessToken === 'string' ? parsed : null;
  } catch {
    return null;
  }
}

function save(session: Session | null): void {
  try {
    if (session === null) {
      sessionStorage.removeItem(SESSION_KEY);
    } else {
      sessionStorage.setItem(SESSION_KEY, JSON.stringify(session));
    }
  } catch {
    // Private mode: the session simply does not outlive the tab.
  }
}

/** What the sign-in screen is currently asking for. */
export type SignInStage = 'credentials' | 'mfa';

/**
 * The session, and the two-step sign-in that produces one.
 *
 * The API deliberately issues NO access token beside an MFA challenge — an
 * enrolled user is not signed in until VerifyMfaCode succeeds. This store keeps
 * that property: `session` stays null through the challenge, so every guard and
 * interceptor treats a half-finished sign-in as signed out.
 */
@Injectable({ providedIn: 'root' })
export class AuthStore {
  private readonly api = inject(AuthApi);

  private readonly sessionState = signal<Session | null>(load());
  private readonly challengeToken = signal<string | null>(null);
  private readonly pendingChangePassword = signal(false);

  readonly session = this.sessionState.asReadonly();
  readonly stage = computed<SignInStage>(() =>
    this.challengeToken() === null ? 'credentials' : 'mfa',
  );

  readonly isSignedIn = computed(() => {
    const session = this.sessionState();
    return session !== null && new Date(session.expiresOnUtc).getTime() > Date.now();
  });

  readonly displayName = computed(() => this.sessionState()?.displayName ?? '');
  readonly capabilities = computed(() => readCapabilities(this.sessionState()?.accessToken));
  readonly employeeId = computed(() =>
    readNumberClaim(this.sessionState()?.accessToken, EMPLOYEE_CLAIM),
  );
  readonly branchIds = computed(() =>
    readNumberClaims(this.sessionState()?.accessToken, BRANCH_CLAIM),
  );
  readonly hasAllBranches = computed(() => {
    const value = readClaims(this.sessionState()?.accessToken)[ALL_BRANCHES_CLAIM];
    return value === true || value === 'true';
  });

  hasCapabilities(required: readonly string[]): boolean {
    const granted = new Set(this.capabilities());
    return required.every((capability) => granted.has(capability));
  }

  /** True when the signed-in user must change their password before anything else. */
  readonly mustChangePassword = computed(() => this.sessionState()?.mustChangePassword ?? false);

  /**
   * Step one. Returns the response so the screen can say what happens next —
   * an MFA prompt, a forced password change, or straight in.
   */
  async signIn(username: string, password: string): Promise<SignInResponse> {
    const response = await firstValueFrom(this.api.signIn({ username, password }));

    if (response.mfaRequired) {
      this.challengeToken.set(response.mfaChallengeToken);
      this.pendingChangePassword.set(response.mustChangePassword);
      return response;
    }

    // A complete sign-in always carries a token; the API's own contract says so.
    if (response.accessToken !== null && response.accessTokenExpiresOnUtc !== null) {
      this.sessionState.set({
        userId: response.userId,
        username: response.username,
        displayName: response.displayName,
        accessToken: response.accessToken,
        expiresOnUtc: response.accessTokenExpiresOnUtc,
        mustChangePassword: response.mustChangePassword,
      });
      save(this.sessionState());
    }

    return response;
  }

  /** Step two, for enrolled users. This is where the session begins. */
  async verifyMfaCode(code: string): Promise<VerifyMfaCodeResponse> {
    const token = this.challengeToken();
    if (token === null) {
      throw new Error('No MFA challenge is in progress.');
    }

    const response = await firstValueFrom(
      this.api.verifyMfaCode({ mfaChallengeToken: token, code }),
    );

    this.sessionState.set({
      userId: response.userId,
      username: response.username,
      displayName: response.displayName,
      accessToken: response.accessToken,
      expiresOnUtc: response.accessTokenExpiresOnUtc,
      mustChangePassword: response.mustChangePassword || this.pendingChangePassword(),
    });
    save(this.sessionState());
    this.challengeToken.set(null);
    this.pendingChangePassword.set(false);

    return response;
  }

  /**
   * Confirms a restored session against the server, and takes the server's word
   * for the display name and the password flag.
   *
   * A token in sessionStorage proves only that a sign-in once succeeded. It says
   * nothing about whether the account has since been locked, or the password
   * reset, or the token revoked — and the client's own expiry check cannot know
   * any of that. A 401 here is handled by the interceptor, which ends the
   * session, so the failure path is deliberately empty.
   */
  async refreshProfile(): Promise<void> {
    if (!this.isSignedIn()) {
      return;
    }

    try {
      const profile = await firstValueFrom(this.api.myProfile());
      this.sessionState.update((current) =>
        current === null
          ? null
          : {
              ...current,
              displayName: profile.displayName,
              mustChangePassword: profile.mustChangePassword,
            },
      );
      save(this.sessionState());
    } catch {
      // A 401 already signed us out. Anything else is a server that is down,
      // and a stored session is the only reason the app is usable at all then.
    }
  }

  /** Abandon a half-finished sign-in and go back to the credentials step. */
  cancelMfa(): void {
    this.challengeToken.set(null);
    this.pendingChangePassword.set(false);
  }

  signOut(): void {
    this.sessionState.set(null);
    this.challengeToken.set(null);
    this.pendingChangePassword.set(false);
    save(null);
  }
}
