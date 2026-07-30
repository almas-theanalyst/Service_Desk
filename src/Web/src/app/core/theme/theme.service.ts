import { DOCUMENT, Injectable, inject, signal } from '@angular/core';

export type ThemeMode = 'light' | 'dark';

export const THEME_STORAGE_KEY = 'ams.theme';

/**
 * The `data-theme` values in index.html. They deliberately keep the stock
 * `material.orange.*` names: DevExtreme looks chart and other visualisation
 * styling up by theme *name*, and an unregistered name silently falls back to
 * the generic palette.
 */
export const DX_THEME: Readonly<Record<ThemeMode, string>> = {
  light: 'material.orange.light',
  dark: 'material.orange.dark',
};

/** Reads the stored choice, falling back to the operating system preference. */
export function resolveThemeMode(): ThemeMode {
  try {
    const stored = localStorage.getItem(THEME_STORAGE_KEY);

    if (stored === 'light' || stored === 'dark') {
      return stored;
    }
  } catch {
    // Storage unavailable under a locked-down policy.
  }

  return globalThis.matchMedia?.('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
}

/**
 * Light and dark, supported from the start.
 *
 * DevExtreme components read the active theme **when they are created** — charts
 * bake in their palette, grids their surface colours. Calling `themes.current()`
 * on a live page leaves anything already rendered on the old theme, which is how
 * a chart ends up light against a dark page.
 *
 * The theme is therefore applied once before bootstrap (see main.ts) and
 * switching reloads. Reloading is the honest implementation of a constraint the
 * control library imposes; the alternative is a page that is half-switched.
 */
@Injectable({ providedIn: 'root' })
export class ThemeService {
  private readonly document = inject(DOCUMENT);

  readonly mode = signal<ThemeMode>(resolveThemeMode()).asReadonly();

  toggle(): void {
    this.setMode(this.mode() === 'dark' ? 'light' : 'dark');
  }

  setMode(mode: ThemeMode): void {
    try {
      this.document.defaultView?.localStorage.setItem(THEME_STORAGE_KEY, mode);
    } catch {
      // Nothing to persist to; the reload below restores the previous theme.
    }

    this.document.defaultView?.location.reload();
  }
}
