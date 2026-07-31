import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it } from 'vitest';

import type { SignInResponse } from '../api/models';

import { SessionService } from './session.service';

function response(overrides: Partial<SignInResponse> = {}): SignInResponse {
  return {
    token: 'token',
    expiresOnUtc: new Date(Date.now() + 60_000).toISOString(),
    userId: 7,
    displayName: 'Vikram Singh',
    roles: ['SuperAdmin'],
    capabilities: ['asset.view'],
    branchIds: [],
    hasAllBranches: true,
    mustChangePassword: false,
    mfaRequired: false,
    challengeToken: null,
    ...overrides,
  };
}

describe('SessionService', () => {
  beforeEach(() => {
    sessionStorage.clear();
    TestBed.resetTestingModule();
  });

  it('SignIn_ThenRestore_KeepsTheSession', () => {
    TestBed.inject(SessionService).signIn(response());

    TestBed.resetTestingModule();

    expect(TestBed.inject(SessionService).isSignedIn()).toBe(true);
  });

  it('Restore_WhenTokenAlreadyExpired_ReportsSignedOut', () => {
    // The important half: a restored expired token puts the user on a dashboard
    // whose every request 401s, which reads as a system fault rather than as
    // "sign in again".
    TestBed.inject(SessionService).signIn(
      response({ expiresOnUtc: new Date(Date.now() - 1_000).toISOString() }),
    );

    TestBed.resetTestingModule();

    expect(TestBed.inject(SessionService).isSignedIn()).toBe(false);
  });

  it('SignOut_ClearsStorage_SoTheNextTabDoesNotInheritIt', () => {
    const session = TestBed.inject(SessionService);
    session.signIn(response());

    session.signOut();

    expect(session.isSignedIn()).toBe(false);
    expect(sessionStorage.getItem('ams.session')).toBeNull();
  });

  it('Has_ForACapabilityNotGranted_ReturnsFalse', () => {
    const session = TestBed.inject(SessionService);
    session.signIn(response({ capabilities: ['asset.view'] }));

    expect(session.has('asset.view')).toBe(true);
    expect(session.has('asset.scrap')).toBe(false);
    expect(session.hasAny(['asset.scrap', 'asset.view'])).toBe(true);
  });

  it('Initials_TakeTheFirstTwoWords', () => {
    const session = TestBed.inject(SessionService);
    session.signIn(response({ displayName: 'Anita Desai' }));

    expect(session.initials()).toBe('AD');
  });
});
