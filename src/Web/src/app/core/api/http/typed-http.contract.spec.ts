import { describe, expect, it } from 'vitest';

import type { TypedHttp } from './typed-http';

/**
 * The compile-time guard, asserted at compile time.
 *
 * Every `@ts-expect-error` below is a test: TypeScript fails the build if the
 * line it marks *stops* being an error, so this file breaks the moment the
 * typed layer goes slack. That is the whole safety net — the app once shipped
 * twenty-five calls to routes the server had never served, and nothing caught
 * it because the client's types were hand-written.
 *
 * The runtime assertion at the bottom exists so the file is a test the runner
 * counts rather than a silent compile unit.
 */
declare const api: TypedHttp;

// Nothing here executes; the compiler is the assertion.
export function compileTimeChecks(): void {
  // --- routes that exist, called correctly -------------------------------
  api.get('/api/reports/dashboard');
  api.get('/api/assets/{assetId}', { path: { assetId: 1 } });
  api.get('/api/devices/discovered', { query: { pendingOnly: true } });
  api.post('/api/devices/discovered/{deviceId}/link', { assetId: 1 }, { path: { deviceId: 2 } });
  api.delete('/api/software-catalog/{entryId}', { path: { entryId: 3 } });

  // --- routes that do not exist ------------------------------------------
  // These are the shapes the hand-written client actually shipped.

  // @ts-expect-error the server never served /api/dashboard/summary
  api.get('/api/dashboard/summary');

  // @ts-expect-error acknowledgements live under /api/allocations
  api.get('/api/acks');

  // @ts-expect-error email settings live under /api/settings/email
  api.get('/api/email-settings');

  // @ts-expect-error there is a pull and a drain, not one sync
  api.post('/api/sap/sync', undefined as never);

  // --- right route, wrong shape ------------------------------------------

  // @ts-expect-error the body field is assetId, not assetIdentifier
  api.post('/api/devices/discovered/{deviceId}/link', { assetIdentifier: 1 }, { path: { deviceId: 2 } });

  // @ts-expect-error the path parameter is deviceId, and it is required
  api.post('/api/devices/discovered/{deviceId}/link', { assetId: 1 }, { path: { id: 2 } });

  // @ts-expect-error a GET route cannot be posted to
  api.post('/api/reports/dashboard', undefined as never);

  // @ts-expect-error a POST route cannot be deleted
  api.delete('/api/devices/discovered/{deviceId}/link', { path: { deviceId: 2 } });
}

describe('TypedHttp contract', () => {
  it('RejectsRoutesTheServerDoesNotServe', () => {
    // If this file compiled, every @ts-expect-error above was a real error and
    // every unmarked call was valid. There is nothing left to check at runtime.
    expect(typeof compileTimeChecks).toBe('function');
  });
});
