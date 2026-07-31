import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';

import { TypedHttp } from './typed-http';

/**
 * The layer that stops the client drifting from the server.
 *
 * The compile-time half of its job cannot be asserted at runtime — a call to a
 * route the API does not serve simply does not build, which is the point, and
 * `typed-http.contract.spec.ts` pins that with `@ts-expect-error`. What is left
 * to check here is the runtime half: that a path parameter lands in the URL,
 * that it is encoded, and that an absent query parameter is absent rather than
 * blank.
 */
describe('TypedHttp', () => {
  let api: TypedHttp;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });

    api = TestBed.inject(TypedHttp);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('Get_WithNoOptions_CallsTheRouteAsWritten', () => {
    api.get('/api/reports/dashboard').subscribe();

    const request = http.expectOne('/api/reports/dashboard');

    expect(request.request.method).toBe('GET');

    request.flush({});
  });

  it('Get_WithAPathParameter_FillsTheSegment', () => {
    api.get('/api/assets/{assetId}', { path: { assetId: 42 } }).subscribe();

    http.expectOne('/api/assets/42').flush({});
  });

  it('Get_WithSeveralPathParameters_FillsEachOne', () => {
    api
      .delete('/api/contracts/{contractId}/assets/{assetId}', {
        path: { contractId: 7, assetId: 9 },
      })
      .subscribe();

    http.expectOne('/api/contracts/7/assets/9').flush({});
  });

  it('Get_WithAPathValueContainingASlash_EncodesIt', () => {
    // QR values and asset numbers reach these routes and both legitimately
    // contain slashes. Unencoded, the value becomes two path segments and the
    // request 404s against a route nobody wrote.
    api.get('/api/assets/by-qr/{qrValue}', { path: { qrValue: 'AMS/2026/0184' } }).subscribe();

    http.expectOne('/api/assets/by-qr/AMS%2F2026%2F0184').flush({});
  });

  it('Get_WithAPathValueContainingASpace_EncodesIt', () => {
    api.get('/api/assets/by-qr/{qrValue}', { path: { qrValue: 'LAP 0184' } }).subscribe();

    http.expectOne('/api/assets/by-qr/LAP%200184').flush({});
  });

  it('Get_WithQueryParameters_PutsThemOnTheUrl', () => {
    api.get('/api/assets', { query: { search: 'latitude', take: 25 } }).subscribe();

    const request = http.expectOne(
      (candidate) =>
        candidate.url === '/api/assets' &&
        candidate.params.get('search') === 'latitude' &&
        candidate.params.get('take') === '25',
    );

    request.flush({ items: [], totalCount: 0 });
  });

  it('Get_WithAnUndefinedQueryParameter_OmitsItEntirely', () => {
    api.get('/api/assets', { query: { search: undefined, take: 10 } }).subscribe();

    const request = http.expectOne((candidate) => candidate.url === '/api/assets');

    // An absent filter and an empty one are different requests: `?search=`
    // asks for the blank search, which matches nothing.
    expect(request.request.params.has('search')).toBe(false);
    expect(request.request.params.get('take')).toBe('10');

    request.flush({ items: [], totalCount: 0 });
  });

  it('Get_WithAFalseQueryParameter_KeepsIt', () => {
    // False is a value, not an absence. Dropping it would silently flip
    // `pendingOnly=false` into the server's default of true.
    api.get('/api/devices/discovered', { query: { pendingOnly: false } }).subscribe();

    const request = http.expectOne((candidate) => candidate.url === '/api/devices/discovered');

    expect(request.request.params.get('pendingOnly')).toBe('false');

    request.flush([]);
  });

  it('Post_SendsTheBody', () => {
    api
      .post('/api/devices/discovered/{deviceId}/link', { assetId: 3 }, { path: { deviceId: 8 } })
      .subscribe();

    const request = http.expectOne('/api/devices/discovered/8/link');

    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ assetId: 3 });

    request.flush(null);
  });

  it('Post_WithNoBody_SendsAnEmptyObjectRatherThanNothing', () => {
    api
      .post('/api/devices/discovered/{deviceId}/ignore', undefined as never, {
        path: { deviceId: 4 },
      })
      .subscribe();

    const request = http.expectOne('/api/devices/discovered/4/ignore');

    // A POST with a null body and no content type is rejected by the model
    // binder on endpoints that declare one, so an absent body is sent as {}.
    expect(request.request.body).toEqual({});

    request.flush(null);
  });

  it('Put_SendsTheBody', () => {
    api
      .put('/api/software-catalog/{entryId}', {
        softwareName: 'Fixture',
        publisher: null,
        licensedSeats: 5,
        contractId: null,
        isBlacklisted: false,
        isActive: true,
      }, { path: { entryId: 2 } })
      .subscribe();

    const request = http.expectOne('/api/software-catalog/2');

    expect(request.request.method).toBe('PUT');
    expect(request.request.body).toMatchObject({ softwareName: 'Fixture', licensedSeats: 5 });

    request.flush(null);
  });

  it('Delete_CallsTheRoute', () => {
    api.delete('/api/software-catalog/{entryId}', { path: { entryId: 5 } }).subscribe();

    const request = http.expectOne('/api/software-catalog/5');

    expect(request.request.method).toBe('DELETE');

    request.flush(null);
  });
});
