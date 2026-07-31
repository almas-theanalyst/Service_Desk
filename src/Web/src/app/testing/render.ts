import { provideZonelessChangeDetection, Type } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { SessionService } from '../core/auth/session.service';

import { Overrides, provideApiStubs } from './api-stubs';

/** What a spec passes in: API data per client, and the caller's capabilities. */
export interface RenderOptions {
  readonly api?: Record<string, Overrides>;
  /** Capabilities the signed-in user holds. Defaults to every one the screen asks for. */
  readonly capabilities?: readonly string[];
  /** Set false to render as nobody, for the sign-in screens. */
  readonly signedIn?: boolean;
  /**
   * Set false to render without waiting for in-flight work.
   *
   * A spec asserting the loading state has to: `whenStable()` waits for the
   * pending request that the loading state exists to describe, so awaiting it
   * hangs until the test times out.
   */
  readonly settle?: boolean;
}

/** A user with everything, so a spec only names capabilities when they matter. */
const ALL_CAPABILITIES = true;

/**
 * Renders a component with stubbed clients and a signed-in session.
 *
 * Zoneless, like the app: `fixture.detectChanges()` alone does not settle a
 * signal-driven template that resolved a resource, so every helper here awaits
 * `whenStable()` — a spec that forgets produces an empty DOM and a puzzling
 * failure.
 */
export async function render<T>(
  component: Type<T>,
  options: RenderOptions = {},
): Promise<ComponentFixture<T>> {
  TestBed.resetTestingModule();

  sessionStorage.clear();

  TestBed.configureTestingModule({
    imports: [component],
    providers: [
      provideZonelessChangeDetection(),
      provideRouter([]),
      ...provideApiStubs(options.api ?? {}),
    ],
  });

  if (options.signedIn !== false) {
    signIn(options.capabilities);
  }

  const fixture = TestBed.createComponent(component);

  fixture.detectChanges();

  if (options.settle !== false) {
    await fixture.whenStable();
    fixture.detectChanges();
  }

  return fixture;
}

/**
 * Puts a session in place before the component renders.
 *
 * Through `SessionService.signIn` rather than by writing storage directly, so
 * the spec exercises the same path the app does — including the expiry check
 * that would otherwise let a spec pass against a session the app would reject.
 */
export function signIn(capabilities: readonly string[] | undefined): void {
  const session = TestBed.inject(SessionService);

  session.signIn({
    token: 'test-token',
    expiresOnUtc: new Date(Date.now() + 3_600_000).toISOString(),
    userId: 1,
    displayName: 'Test Administrator',
    roles: ['SuperAdmin'],
    capabilities: capabilities ? [...capabilities] : [],
    branchIds: [1],
    hasAllBranches: ALL_CAPABILITIES,
    mustChangePassword: false,
    mfaRequired: false,
    challengeToken: null,
  });
}

/** The rendered text, whitespace-collapsed, for asserting what a user reads. */
export function text(fixture: ComponentFixture<unknown>): string {
  return (fixture.nativeElement as HTMLElement).textContent?.replace(/\s+/g, ' ').trim() ?? '';
}

/** Every element matching a selector. */
export function all(fixture: ComponentFixture<unknown>, selector: string): HTMLElement[] {
  return [...(fixture.nativeElement as HTMLElement).querySelectorAll<HTMLElement>(selector)];
}

/** The first element matching a selector, or null. */
export function one(fixture: ComponentFixture<unknown>, selector: string): HTMLElement | null {
  return (fixture.nativeElement as HTMLElement).querySelector<HTMLElement>(selector);
}

/** Clicks an element and lets the resulting work settle. */
export async function click(
  fixture: ComponentFixture<unknown>,
  element: HTMLElement,
): Promise<void> {
  element.click();
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();
}

/** The first button whose visible text contains the given words. */
export function buttonWith(
  fixture: ComponentFixture<unknown>,
  label: string,
): HTMLElement | undefined {
  return all(fixture, 'div.dx-button, button').find((element) =>
    (element.textContent ?? '').toLowerCase().includes(label.toLowerCase()),
  );
}
