import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { provideZonelessChangeDetection, runInInjectionContext, Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import {
  ActivatedRouteSnapshot,
  CanActivateFn,
  Router,
  RouterStateSnapshot,
  Routes,
  UrlTree,
  provideRouter,
} from '@angular/router';
import { beforeEach, describe, expect, it } from 'vitest';

import { routes } from './app.routes';
import { SessionService } from './core/auth/session.service';
import { NAV_ITEMS } from './core/nav/nav-items';

const SHELL = routes.find((route) => route.path === '' && route.children !== undefined);
const CHILDREN = SHELL?.children ?? [];

/** Every child route that actually renders a screen, `/`-prefixed to match the nav. */
const SCREENS = CHILDREN.filter((route) => route.loadComponent !== undefined).map((route) => ({
  path: `/${route.path}`,
  route,
}));

function session(capabilities: readonly string[]) {
  const service = TestBed.inject(SessionService);

  service.signIn({
    token: 'a-token',
    expiresOnUtc: new Date(Date.now() + 3_600_000).toISOString(),
    userId: 1,
    displayName: 'Vikram Singh',
    roles: ['Auditor'],
    capabilities: [...capabilities],
    branchIds: [1],
    hasAllBranches: true,
    mustChangePassword: false,
    mfaRequired: false,
    challengeToken: null,
  } as never);

  return service;
}

/** Runs a guard the way the router does, and reports whether it let the caller through. */
function allows(guard: CanActivateFn): boolean {
  const injector = TestBed.inject(Injector);

  const result = runInInjectionContext(injector, () =>
    guard({} as ActivatedRouteSnapshot, { url: '/wherever' } as RouterStateSnapshot),
  );

  return result === true;
}

/**
 * The route table, checked as a table.
 *
 * Three things can go wrong here and none of them is a compile error. A route
 * can load the wrong lazy chunk, because `loadComponent` returns whatever the
 * module exports and every screen component satisfies the same type. A screen
 * can lose its capability guard, which offers it to everybody and then greets
 * them with a wall of 403s. And the nav can advertise a path the router does
 * not know, or advertise it under a capability the guard does not accept — a
 * link that appears in the sidebar and bounces the moment it is clicked.
 *
 * Loading every chunk is also the only thing that proves the imports resolve at
 * all; a renamed export in a lazily-loaded file compiles and fails on click.
 */
describe('routes', () => {
  beforeEach(() => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      providers: [
        provideZonelessChangeDetection(),
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });

    sessionStorage.clear();
  });

  it('Shell_IsBehindTheSignedInGuard', () => {
    // Everything except the login page hangs off this one route. Losing its
    // guard would open the whole application.
    expect(SHELL?.canActivate).toBeDefined();
    expect(SHELL?.canActivate).toHaveLength(1);
  });

  it('Login_IsReachableWithoutBeingSignedIn', () => {
    const login = routes.find((route) => route.path === 'login');

    // The one route that must not be guarded, for the obvious reason.
    expect(login).toBeDefined();
    expect(login?.canActivate).toBeUndefined();
  });

  it('UnknownPaths_GoHomeRatherThanNowhere', () => {
    const fallback = routes.at(-1);

    // A stale bookmark or a typed URL lands on the landing redirect, which
    // sends people to the first screen they can actually open.
    expect(fallback?.path).toBe('**');
    expect(fallback?.redirectTo).toBe('');
  });

  it('Landing_IsAGuardRatherThanARedirectTo', () => {
    const landing = CHILDREN.find((route) => route.path === '' && route.pathMatch === 'full');

    // Where "home" is depends on what the person can see: a technician has no
    // dashboard. A static redirectTo would send half the staff to a 403.
    expect(landing?.canActivate).toBeDefined();
    expect(landing?.redirectTo).toBeUndefined();
  });

  for (const { path, route } of SCREENS) {
    it(`${path} loads its component`, async () => {
      const loaded = await (route.loadComponent as () => Promise<unknown>)();

      // A renamed export in a lazily-loaded file compiles and fails on click.
      expect(loaded).toBeTypeOf('function');
      expect((loaded as { name: string }).name.length).toBeGreaterThan(0);
    });
  }

  it('EveryScreenIsLazyRatherThanBundledIntoTheShell', () => {
    // A technician who only opens the service desk should not download the SAP
    // log and the discovery fleet to get there.
    for (const child of CHILDREN) {
      if (child.path === '') {
        continue;
      }

      expect(child.component).toBeUndefined();
      expect(child.loadComponent).toBeDefined();
    }
  });

  it('EveryPathAppearsOnce', () => {
    const paths = CHILDREN.map((child) => child.path);

    // The router takes the first match, so a duplicated path makes the second
    // one dead code that still looks wired up.
    expect(new Set(paths).size).toBe(paths.length);
  });

  it('OnlySelfServiceScreensGoUnguarded', () => {
    const unguarded = SCREENS.filter(({ route }) => route.canActivate === undefined).map(
      ({ path }) => path,
    );

    // Each of these is something a signed-in person does for their own account,
    // where there is no capability to check against. Anything else appearing
    // here is a screen that lost its guard.
    expect(unguarded.sort()).toEqual(['/my-assets', '/notifications', '/security/mfa']);
  });

  it('EveryNavItemPointsAtARouteThatExists', () => {
    const known = new Set(SCREENS.map(({ path }) => path));

    for (const item of NAV_ITEMS) {
      expect(known.has(item.path), `${item.text} → ${item.path}`).toBe(true);
    }
  });

  it('EveryGuardedScreenIsAdvertisedUnderTheCapabilityItActuallyAccepts', () => {
    for (const item of NAV_ITEMS) {
      const screen = SCREENS.find(({ path }) => path === item.path);
      const guards = (screen?.route.canActivate ?? []) as readonly CanActivateFn[];

      if (guards.length === 0) {
        expect(item.capability, `${item.text} is unguarded`).toBeNull();
        continue;
      }

      expect(item.capability, `${item.text} is guarded but advertised freely`).not.toBeNull();

      TestBed.resetTestingModule();
      TestBed.configureTestingModule({
        providers: [
          provideZonelessChangeDetection(),
          provideRouter([]),
          provideHttpClient(),
          provideHttpClientTesting(),
        ],
      });

      sessionStorage.clear();
      session([item.capability as string]);

      // The nav decides what to show from `item.capability`; the router decides
      // what to allow from its guard. Drift between them is a link somebody can
      // see and cannot open.
      expect(allows(guards[0]), `${item.text} shown for ${item.capability} but refused`).toBe(true);
    }
  });

  it('AGuardedScreenRefusesSomebodyHoldingOnlyOtherCapabilities', () => {
    const assets = SCREENS.find(({ path }) => path === '/assets');
    const guard = (assets?.route.canActivate as readonly CanActivateFn[])[0];

    session(['request.view']);

    const injector = TestBed.inject(Injector);

    const result = runInInjectionContext(injector, () =>
      guard({} as ActivatedRouteSnapshot, { url: '/assets' } as RouterStateSnapshot),
    );

    // Not merely falsy: the guard hands back a UrlTree so the person lands
    // somewhere they can use rather than on a blank page.
    expect(result).toBeInstanceOf(UrlTree);
    expect(String(result)).toContain('/my-assets');
  });

  it('AGuardedScreenRefusesSomebodyNotSignedInAtAll', () => {
    const assets = SCREENS.find(({ path }) => path === '/assets');
    const guard = (assets?.route.canActivate as readonly CanActivateFn[])[0];

    const injector = TestBed.inject(Injector);

    const result = runInInjectionContext(injector, () =>
      guard({} as ActivatedRouteSnapshot, { url: '/assets' } as RouterStateSnapshot),
    );

    // Sending them to /my-assets would bounce them straight back through the
    // shell's own guard; the capability guard has to name the login page.
    expect(String(result)).toContain('/login');
  });

  it('RouterAcceptsTheTableAsWritten', () => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      providers: [
        provideZonelessChangeDetection(),
        provideRouter(routes as Routes),
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });

    // Cheap, and it catches the malformed-config errors the router only raises
    // when it is handed the real table.
    expect(TestBed.inject(Router).config.length).toBe(routes.length);
  });
});
