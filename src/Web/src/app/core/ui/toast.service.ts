import { Injectable, signal } from '@angular/core';

export type ToastKind = 'success' | 'error' | 'info';

export interface ToastMessage {
  readonly text: string;
  readonly kind: ToastKind;
  /** Distinguishes two identical messages so the toast re-shows. */
  readonly issuedAt: number;
}

/**
 * One toast host for the whole app, driven by a signal.
 *
 * Centralised because the alternative — a `<dx-toast>` per screen — stacks two
 * of them the moment a dialog reports success and the list behind it reports a
 * reload, and the user reads the second as a second event.
 *
 * Failures go through `error()` rather than being thrown away: an action that
 * silently does nothing is the single most expensive UI defect, because the
 * user repeats it.
 */
@Injectable({ providedIn: 'root' })
export class ToastService {
  private readonly current = signal<ToastMessage | null>(null);

  readonly message = this.current.asReadonly();

  success(text: string): void {
    this.show(text, 'success');
  }

  error(text: string): void {
    this.show(text, 'error');
  }

  info(text: string): void {
    this.show(text, 'info');
  }

  /** Turns whatever a failed call threw into something worth reading. */
  failure(error: unknown, fallback: string): void {
    const text = error instanceof Error && error.message ? error.message : fallback;
    this.show(text, 'error');
  }

  dismiss(): void {
    this.current.set(null);
  }

  private show(text: string, kind: ToastKind): void {
    this.current.set({ text, kind, issuedAt: Date.now() });
  }
}
