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

  /**
   * Turns whatever a failed call threw into something worth reading.
   *
   * The server writes its refusals carefully — "Asset number LAP-2026-0184 is
   * already in use", "That subcategory does not belong to the chosen category"
   * — and each is the difference between somebody fixing their input and
   * somebody raising a ticket. They arrive as RFC 9457 problem details inside
   * an `HttpErrorResponse`, which is *not* an `Error`, so reading only
   * `Error.message` threw every one of them away and showed the caller's
   * generic wording instead.
   *
   * The fallback is still used when the body says nothing actionable — a 500
   * with an empty body is better described by the caller than by
   * "Http failure response for /api/assets: 500 Internal Server Error".
   */
  failure(error: unknown, fallback: string): void {
    this.show(failureMessage(error, fallback), 'error');
  }

  dismiss(): void {
    this.current.set(null);
  }

  private show(text: string, kind: ToastKind): void {
    this.current.set({ text, kind, issuedAt: Date.now() });
  }
}

/**
 * The best message a failed call can be described by.
 *
 * Exported because a dialog that stays open shows the reason inline rather than
 * in a toast, and every one of those was reading `Error.message` directly — a
 * check `HttpErrorResponse` fails, since it implements the `Error` interface
 * without extending the class. That threw away every refusal the server took
 * the trouble to word and showed the caller's generic sentence instead. One
 * extractor, used by both paths, is the only way those stay in step.
 */
export function failureMessage(error: unknown, fallback: string): string {
  return describe(error) ?? fallback;
}

/** The most specific message the failure carries, or null if it carries none. */
function describe(error: unknown): string | null {
  if (typeof error !== 'object' || error === null) {
    return null;
  }

  const body = (error as { error?: unknown }).error;

  if (typeof body === 'string' && body.trim()) {
    return body;
  }

  if (typeof body === 'object' && body !== null) {
    // Detail before title: "Asset number X is already in use" says more than
    // "Conflict", and problem details carry both.
    const detail = (body as { detail?: unknown }).detail;

    if (typeof detail === 'string' && detail.trim()) {
      return detail;
    }

    const title = (body as { title?: unknown }).title;

    if (typeof title === 'string' && title.trim()) {
      return title;
    }
  }

  // A plain Error thrown client-side. Checked last so an HttpErrorResponse —
  // whose own `message` is the unreadable "Http failure response for ..." —
  // never reaches it.
  return error instanceof Error && error.message ? error.message : null;
}
