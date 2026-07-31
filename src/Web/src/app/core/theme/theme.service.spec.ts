import { describe, expect, it, beforeEach, afterEach, vi } from 'vitest';

import { DX_THEME, THEME_STORAGE_KEY, resolveThemeMode } from './theme.service';

/**
 * Which theme the page starts in.
 *
 * Resolved before bootstrap, because DevExtreme components read the active
 * theme when they are constructed — a chart bakes in its palette, a grid its
 * surface colours. Getting this wrong does not mis-style one element; it leaves
 * whole controls on the opposite theme from the page around them.
 */
describe('resolveThemeMode', () => {
  const originalMatchMedia = globalThis.matchMedia;

  beforeEach(() => {
    localStorage.clear();
  });

  afterEach(() => {
    globalThis.matchMedia = originalMatchMedia;
    localStorage.clear();
  });

  it('WithAStoredChoice_UsesIt', () => {
    localStorage.setItem(THEME_STORAGE_KEY, 'dark');

    // A deliberate choice outranks the operating system's: somebody who picked
    // light on a dark-mode laptop meant it.
    expect(resolveThemeMode()).toBe('dark');
  });

  it('WithAStoredLightChoice_UsesItEvenWhenTheSystemPrefersDark', () => {
    localStorage.setItem(THEME_STORAGE_KEY, 'light');

    globalThis.matchMedia = (() => ({ matches: true })) as unknown as typeof globalThis.matchMedia;

    expect(resolveThemeMode()).toBe('light');
  });

  it('WithNothingStored_FollowsTheSystem', () => {
    globalThis.matchMedia = (() => ({ matches: true })) as unknown as typeof globalThis.matchMedia;

    expect(resolveThemeMode()).toBe('dark');
  });

  it('WithNothingStoredAndALightSystem_UsesLight', () => {
    globalThis.matchMedia = (() => ({ matches: false })) as unknown as typeof globalThis.matchMedia;

    expect(resolveThemeMode()).toBe('light');
  });

  it('WithARubbishStoredValue_IgnoresIt', () => {
    localStorage.setItem(THEME_STORAGE_KEY, 'neon');

    globalThis.matchMedia = (() => ({ matches: false })) as unknown as typeof globalThis.matchMedia;

    // Storage is editable by anybody with a console open, and an unrecognised
    // value must not leave the app themeless.
    expect(resolveThemeMode()).toBe('light');
  });

  it('WhenStorageThrows_StillResolves', () => {
    const getItem = Storage.prototype.getItem;

    Storage.prototype.getItem = vi.fn(() => {
      throw new Error('Blocked by policy');
    });

    globalThis.matchMedia = (() => ({ matches: false })) as unknown as typeof globalThis.matchMedia;

    try {
      // A locked-down browser policy makes localStorage throw on access rather
      // than return null, and a theme lookup must not take the page down.
      expect(resolveThemeMode()).toBe('light');
    } finally {
      Storage.prototype.getItem = getItem;
    }
  });

  it('WithNoMatchMediaAtAll_FallsBackToLight', () => {
    globalThis.matchMedia = undefined as unknown as typeof globalThis.matchMedia;

    expect(resolveThemeMode()).toBe('light');
  });

  it('DxTheme_NamesARealThemeForBothModes', () => {
    expect(DX_THEME.light.length).toBeGreaterThan(0);
    expect(DX_THEME.dark.length).toBeGreaterThan(0);
    expect(DX_THEME.light).not.toBe(DX_THEME.dark);
  });
});
