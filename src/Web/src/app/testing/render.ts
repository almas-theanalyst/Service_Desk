import {
  provideZonelessChangeDetection,
  TemplateRef,
  Type,
  ViewContainerRef,
} from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { SessionService } from '../core/auth/session.service';

import { Overrides, provideApiStubs } from './api-stubs';

/**
 * Canvas, enough of it for DevExtreme to start.
 *
 * `dx-chart` probes which image formats it could export to by calling
 * `toDataURL` and reading the result — jsdom returns null without the native
 * `canvas` package, and the probe throws before a single bar is drawn. Adding
 * that package pulls a C++ toolchain into the build for a test that never
 * exports anything, so the two methods it touches are stubbed instead.
 *
 * Run at import time because the probe happens during the chart's own
 * construction, before any spec body gets a chance to arrange anything.
 */
if (typeof HTMLCanvasElement !== 'undefined') {
  HTMLCanvasElement.prototype.toDataURL = (): string => 'data:image/png;base64,';
  HTMLCanvasElement.prototype.getContext = (() => null) as unknown as HTMLCanvasElement['getContext'];
}

/** What a spec passes in: API data per client, and the caller's capabilities. */
export interface RenderOptions {
  readonly api?: Record<string, Overrides>;
  /** Capabilities the signed-in user holds. Defaults to every one the screen asks for. */
  readonly capabilities?: readonly string[];
  /**
   * Inputs to set before the first render.
   *
   * A required input must be bound before change detection runs, or Angular
   * throws NG0950 rather than rendering — so a spec cannot set them after
   * `render` returns.
   */
  readonly inputs?: Record<string, unknown>;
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
      // A catch-all, not an empty route table. Screens navigate on click, and
      // an unknown route rejects asynchronously — surfacing as an unhandled
      // rejection that fails the whole run from a different spec file than the
      // one that caused it.
      provideRouter([{ path: '**', children: [] }]),
      ...provideApiStubs(options.api ?? {}),
    ],
  });

  if (options.signedIn !== false) {
    signIn(options.capabilities);
  }

  const fixture = TestBed.createComponent(component);

  for (const [name, value] of Object.entries(options.inputs ?? {})) {
    fixture.componentRef.setInput(name, value);
  }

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

/**
 * Opens a dialog and lets its content render.
 *
 * A `dx-popup` renders nothing at all while closed — its body lives in a
 * `*dxTemplate` that DevExtreme only instantiates on show. So a spec that only
 * calls the component's methods never runs the template, and every conditional
 * in it — the branch a transfer type selects, the fields a master kind shows —
 * goes unexercised while the spec still passes.
 */
export async function open(fixture: ComponentFixture<unknown>): Promise<void> {
  const visible = (fixture.componentInstance as { visible?: { set: (on: boolean) => void } })
    .visible;

  visible?.set(true);

  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();
}

/** The rendered text, whitespace-collapsed, for asserting what a user reads. */
export function text(fixture: ComponentFixture<unknown>): string {
  return (fixture.nativeElement as HTMLElement).textContent?.replace(/\s+/g, ' ').trim() ?? '';
}

/**
 * What a user reads inside an open dialog.
 *
 * `dx-popup` renders into an overlay appended to `document.body`, not inside
 * the component's own element — so {@link text} sees an empty string however
 * open the dialog is, and a spec asserting on it fails in a way that suggests
 * the template is broken rather than that it is somewhere else.
 */
export function dialogText(): string {
  return document.body.textContent?.replace(/\s+/g, ' ').trim() ?? '';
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
  return all(fixture, 'dx-button, .dx-button, button').find((element) =>
    (element.textContent ?? '').toLowerCase().includes(label.toLowerCase()),
  );
}

/**
 * The buttons one row offers, rendered on their own.
 *
 * The grid draws no rows here — it measures its container and jsdom reports
 * every element as zero-sized — so the per-row action template never runs, and
 * what a row offers is decided entirely inside it: approve and reject on a
 * requested transfer, complete on an approved one, nothing on a finished one.
 * That is row-level authorisation, and leaving it unexercised because the
 * surrounding grid will not paint is the wrong trade.
 *
 * So the template is rendered directly with a cell context — the same
 * `{ $implicit: cell }` shape `EntityGrid` passes it through `ngTemplateOutlet`,
 * which is how DevExtreme reaches it in the browser. Nothing about the grid is
 * simulated: this renders the host screen's own markup, with the host screen's
 * own handlers bound.
 */
export function rowActions<TRow>(
  fixture: ComponentFixture<unknown>,
  row: TRow,
): { readonly text: string; readonly buttons: readonly HTMLElement[]; readonly host: HTMLElement } {
  const grid = fixture.debugElement.query((node) =>
    (node.nativeElement as HTMLElement | null)?.tagName?.toLowerCase() === 'ams-entity-grid',
  );

  const template = (grid?.componentInstance as { actions?: () => TemplateRef<unknown> | null })
    ?.actions?.();

  if (!template) {
    throw new Error('That screen binds no [actions] template to its grid.');
  }

  const container = TestBed.inject(ViewContainerRef, null) ?? fixture.componentRef.injector.get(ViewContainerRef);
  const view = container.createEmbeddedView(template, { $implicit: { data: row } });

  view.detectChanges();

  const host = document.createElement('div');

  for (const node of view.rootNodes as Node[]) {
    host.appendChild(node);
  }

  return {
    text: (host.textContent ?? '').replace(/\s+/g, ' ').trim(),
    buttons: [...host.querySelectorAll<HTMLElement>('dx-button, .dx-button, button')],
    host,
  };
}

/**
 * What `dx-data-grid` was handed, since it will not render rows here.
 *
 * The grid measures itself before drawing, and jsdom reports every element as
 * zero-sized, so its body stays empty however long the spec waits. Asserting on
 * the data bound to it is the honest alternative: the column definitions are
 * asserted separately, and the grid's own rendering is DevExtreme's to test.
 */
export function gridData<TRow>(fixture: ComponentFixture<unknown>): readonly TRow[] {
  const grid = one(fixture, 'ams-entity-grid');

  if (grid === null) {
    return [];
  }

  const componentRef = (fixture.debugElement.query(
    (node) => node.nativeElement === grid,
  )?.componentInstance ?? null) as { data?: () => readonly TRow[] } | null;

  return componentRef?.data?.() ?? [];
}
