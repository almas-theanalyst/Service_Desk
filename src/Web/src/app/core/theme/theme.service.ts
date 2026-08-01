import { DOCUMENT, Injectable, inject, signal } from '@angular/core';

export type ThemeMode = 'light' | 'dark';

export const THEME_STORAGE_KEY = 'ams.theme';

/**
 * The `data-theme` values in index.html. They deliberately keep the stock
 * `material.orange.*` names: DevExtreme looks chart and other visualisation
 * styling up by theme *name*, and an unregistered name silently falls back to
 * the generic palette.
 *
 * The `.compact` suffix is part of the name, not decoration. DevExtreme
 * confirms a theme has loaded by reading `.dx-theme-marker`'s font-family out
 * of the compiled sheet and matching it against these strings, and building at
 * `$size: 'compact'` writes the size into that marker. Leave the suffix off and
 * the match fails, DevExtreme waits for a theme that will never arrive, and the
 * app boots to a blank page — no error, because as far as it is concerned it is
 * still loading.
 */
export const DX_THEME: Readonly<Record<ThemeMode, string>> = {
  light: 'material.orange.light.compact',
  dark: 'material.orange.dark.compact',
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
