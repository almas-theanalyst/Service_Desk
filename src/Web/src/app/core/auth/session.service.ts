import { DOCUMENT, Injectable, computed, inject, signal } from '@angular/core';

import type { SignInResponse } from '../api/models';

export interface Session {
  readonly displayName: string;
  readonly roles: readonly string[];
  /**
   * What the holder may do, so the UI can hide what it must not offer.
   *
   * A hint, never a check. The API re-checks every request against the signed
   * token, because this list lives in browser storage and anything there can be
   * edited by the person it is meant to restrict.
   */
  readonly userId: number;
  readonly capabilities: readonly string[];
  readonly branchIds: readonly number[];
  readonly hasAllBranches: boolean;
  readonly accessToken: string;
  readonly expiresOnUtc: string;
  readonly mustChangePassword: boolean;
}

const STORAGE_KEY = 'ams.session';

/**
 * Who is signed in, and where that survives a reload.
 *
 * `sessionStorage`, not `localStorage`: AMS is used on shared administrative
 * machines, and a bearer token left behind after the tab closes is a credential
 * the next person inherits silently. Closing the tab ends the session — the
 * cost is one extra sign-in, and the alternative cost is an allocation approved
 * under somebody else's name with nothing on screen to reveal it.
 *
 * An expired token is not a session. Restoring one puts the user on a dashboard
 * whose every request 401s, which reads as a system fault when the honest answer
 * is "sign in again".
 */
@Injectable({ providedIn: 'root' })
export class SessionService {
  private readonly document = inject(DOCUMENT);

  private readonly current = signal<Session | null>(this.restore());

  readonly session = this.current.asReadonly();

  readonly isSignedIn = computed(() => this.current() !== null);

  readonly capabilities = computed<readonly string[]>(() => this.current()?.capabilities ?? []);

  readonly roles = computed<readonly string[]>(() => this.current()?.roles ?? []);

  /** Falls back to a dash rather than leaving a gap in the header. */
  readonly displayName = computed(() => this.current()?.displayName ?? '—');

  /** Who is signed in, for the actions that act as them. */
  readonly userId = computed(() => this.current()?.userId ?? null);

  /** Two letters for the avatar chip. */
  readonly initials = computed(() =>
    this.displayName()
      .split(' ')
      .map((part) => part[0] ?? '')
      .join('')
      .slice(0, 2)
      .toUpperCase(),
  );

  /** The primary role, for the chip beside the name. A user holds many. */
  readonly primaryRole = computed(() => this.current()?.roles[0] ?? '');

  signIn(response: SignInResponse): void {
    const session: Session = {
      userId: response.userId,
      displayName: response.displayName,
      roles: response.roles,
      capabilities: response.capabilities,
      branchIds: response.branchIds,
      hasAllBranches: response.hasAllBranches,
      accessToken: response.token,
      expiresOnUtc: response.expiresOnUtc,
      mustChangePassword: response.mustChangePassword,
    };

    this.current.set(session);

    try {
      this.store()?.setItem(STORAGE_KEY, JSON.stringify(session));
    } catch {
      // Storage disabled by policy. The session still works for this page; a
      // reload returns to sign-in, which is the safe direction to fail in.
    }
  }

  signOut(): void {
    this.current.set(null);

    try {
      this.store()?.removeItem(STORAGE_KEY);
    } catch {
      // Nothing to clear.
    }
  }

  has(capability: string): boolean {
    return this.current()?.capabilities.includes(capability) === true;
  }

  hasAny(capabilities: readonly string[]): boolean {
    return capabilities.some((capability) => this.has(capability));
  }

  private restore(): Session | null {
    try {
      const raw = this.store()?.getItem(STORAGE_KEY);

      if (!raw) {
        return null;
      }

      const stored = JSON.parse(raw) as Session;

      if (Date.parse(stored.expiresOnUtc) <= Date.now()) {
        this.store()?.removeItem(STORAGE_KEY);
        return null;
      }

      return stored;
    } catch {
      // Unreadable or malformed. Treat as signed out rather than guessing.
      return null;
    }
  }

  private store(): Storage | undefined {
    return this.document.defaultView?.sessionStorage;
  }
}
