import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideZonelessChangeDetection } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';

import { bearerTokenInterceptor } from './bearer-token.interceptor';
import { SessionService } from './session.service';

const SESSION = {
  token: 'a-token',
  expiresOnUtc: new Date(Date.now() + 3_600_000).toISOString(),
  userId: 1,
  displayName: 'Vikram Singh',
  roles: ['SuperAdmin'],
  capabilities: ['asset.view'],
  branchIds: [1],
  hasAllBranches: true,
  mustChangePassword: false,
  mfaRequired: false,
  challengeToken: null,
};

/**
 * What gets attached, and what happens when the server stops accepting it.
 *
 * Two behaviours worth pinning. The token goes on API calls and nothing else —
 * attaching it to a third-party URL would hand somebody a working credential.
 * And a 401 on an ordinary call ends the session, while a 401 from the sign-in
 * endpoints is just a wrong password and must not.
 */
describe('bearerTokenInterceptor', () => {
  let http: HttpTestingController;
  let client: HttpClient;
  let session: SessionService;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      providers: [
        provideZonelessChangeDetection(),
        provideRouter([{ path: '**', children: [] }]),
        provideHttpClient(withInterceptors([bearerTokenInterceptor])),
        provideHttpClientTesting(),
      ],
    });

    session = TestBed.inject(SessionService);
    client = TestBed.inject(HttpClient);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('Intercept_WithASession_AttachesTheBearer', () => {
    session.signIn(SESSION);

    client.get('/api/assets').subscribe();

    const request = http.expectOne('/api/assets');

    expect(request.request.headers.get('Authorization')).toBe('Bearer a-token');

    request.flush({});
  });

  it('Intercept_WithNoSession_SendsNoHeader', () => {
    client.get('/api/assets').subscribe();

    const request = http.expectOne('/api/assets');

    // The sign-in call itself goes out unauthenticated, and so does anything
    // fired before a session exists.
    expect(request.request.headers.has('Authorization')).toBe(false);

    request.flush({});
  });

  it('Intercept_ANonApiUrl_SendsNoHeader', () => {
    session.signIn(SESSION);

    client.get('https://example.com/thing').subscribe();

    const request = http.expectOne('https://example.com/thing');

    // The whole reason the prefix is checked: a bearer token on a request to
    // somebody else's host is a credential handed to a third party.
    expect(request.request.headers.has('Authorization')).toBe(false);

    request.flush({});
  });

  it('Intercept_A401OnAnOrdinaryCall_EndsTheSession', () => {
    session.signIn(SESSION);

    client.get('/api/assets').subscribe({ error: () => undefined });

    http.expectOne('/api/assets').flush(null, { status: 401, statusText: 'Unauthorized' });

    // An expired token leaves the user on a dashboard where every request
    // fails, which reads as the system being broken rather than as "sign in
    // again".
    expect(session.session()).toBeNull();
  });

  it('Intercept_A401FromSignIn_LeavesTheSessionAlone', () => {
    session.signIn(SESSION);

    client.post('/api/identity/login', {}).subscribe({ error: () => undefined });

    http
      .expectOne('/api/identity/login')
      .flush(null, { status: 401, statusText: 'Unauthorized' });

    // A wrong password typed on the change-password screen is not an expired
    // session, and signing somebody out for it would lose their work.
    expect(session.session()).not.toBeNull();
  });

  it('Intercept_A403_LeavesTheSessionAlone', () => {
    session.signIn(SESSION);

    client.get('/api/sap/logs').subscribe({ error: () => undefined });

    http.expectOne('/api/sap/logs').flush(null, { status: 403, statusText: 'Forbidden' });

    // Forbidden means the token is good and the capability is not. Signing out
    // would suggest the credential was the problem.
    expect(session.session()).not.toBeNull();
  });

  it('Intercept_A401_StillRethrowsSoTheScreenStopsLoading', () => {
    session.signIn(SESSION);

    let failed = false;

    client.get('/api/assets').subscribe({ error: () => (failed = true) });

    http.expectOne('/api/assets').flush(null, { status: 401, statusText: 'Unauthorized' });

    // Swallowing it would leave a spinner running forever on a screen that is
    // about to be navigated away from anyway.
    expect(failed).toBe(true);
  });
});
