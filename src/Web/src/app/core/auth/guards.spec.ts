import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, RouterStateSnapshot, UrlTree, provideRouter } from '@angular/router';
import { beforeEach, describe, expect, it } from 'vitest';

import type { SignInResponse } from '../api/models';

import { authGuard, requireCapability } from './guards';
import { SessionService } from './session.service';

const ROUTE = {} as ActivatedRouteSnapshot;
const STATE = { url: '/assets' } as RouterStateSnapshot;

function signIn(capabilities: string[]): void {
  const response: SignInResponse = {
    token: 'token',
    expiresOnUtc: new Date(Date.now() + 60_000).toISOString(),
    userId: 12,
    displayName: 'Suresh Kumar',
    roles: ['Technician'],
    capabilities,
    branchIds: [1],
    hasAllBranches: false,
    mustChangePassword: false,
    mfaRequired: false,
    challengeToken: null,
  };

  TestBed.inject(SessionService).signIn(response);
}

describe('route guards', () => {
  beforeEach(() => {
    sessionStorage.clear();
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
  });

  it('AuthGuard_WhenSignedOut_SendsToLoginCarryingTheDestination', () => {
    const result = TestBed.runInInjectionContext(() => authGuard(ROUTE, STATE));

    expect(result).toBeInstanceOf(UrlTree);
    expect(String(result)).toContain('returnUrl=%2Fassets');
  });

  it('AuthGuard_WhenSignedIn_Allows', () => {
    signIn([]);

    expect(TestBed.runInInjectionContext(() => authGuard(ROUTE, STATE))).toBe(true);
  });

  it('RequireCapability_WithTheCapability_Allows', () => {
    signIn(['asset.view']);

    const guard = requireCapability('asset.view');

    expect(TestBed.runInInjectionContext(() => guard(ROUTE, STATE))).toBe(true);
  });

  it('RequireCapability_WithoutIt_RedirectsRatherThanShowingA403Screen', () => {
    // Routing someone to a screen whose every call returns 403 reads as a broken
    // application rather than as a permission they do not hold.
    signIn(['request.view']);

    const guard = requireCapability('asset.view');
    const result = TestBed.runInInjectionContext(() => guard(ROUTE, STATE));

    expect(result).toBeInstanceOf(UrlTree);
    expect(String(result)).toBe('/my-assets');
  });

  it('RequireCapability_WithAnyOfSeveral_Allows', () => {
    signIn(['request.view']);

    const guard = requireCapability('asset.view', 'request.view');

    expect(TestBed.runInInjectionContext(() => guard(ROUTE, STATE))).toBe(true);
  });
});
