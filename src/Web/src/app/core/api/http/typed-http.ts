import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import type { paths } from '../generated/ams-api';

/**
 * The API's own route table, as TypeScript types.
 *
 * `ams-api.d.ts` is generated from the running API's OpenAPI document
 * (`npm run api:types`). Every route, path parameter, request body and response
 * shape below is derived from it, so a client that calls a route the API does
 * not serve — or sends the wrong body to one it does — is a compile error
 * rather than a 404 somebody finds in a browser console.
 *
 * This matters because it already went wrong: the first hand-written client
 * drifted to twenty-five calls against routes that had never existed, while
 * eighty-nine real endpoints went unused. Both sides looked perfectly
 * reasonable in review.
 */
type Paths = paths;

/** Routes serving a given verb. */
type PathsFor<M extends string> = {
  [P in keyof Paths]: Paths[P] extends { [K in M]: unknown } ? (Paths[P][M & keyof Paths[P]] extends undefined | never ? never : P) : never;
}[keyof Paths];

type Operation<P extends keyof Paths, M extends string> = P extends keyof Paths
  ? M extends keyof Paths[P]
    ? Paths[P][M]
    : never
  : never;

/** The 2xx JSON body, or void for the endpoints that answer 204. */
type ResponseBody<T> = T extends { responses: infer R }
  ? R extends { 200: { content: { 'application/json': infer B } } }
    ? B
    : R extends { 201: { content: { 'application/json': infer B } } }
      ? B
      : void
  : void;

type RequestBody<T> = T extends { requestBody?: { content: { 'application/json': infer B } } }
  ? B
  : T extends { requestBody: { content: { 'application/json': infer B } } }
    ? B
    : never;

type PathParams<T> = T extends { parameters: { path: infer P } } ? (P extends null ? never : P) : never;
type QueryParams<T> = T extends { parameters: { query?: infer Q } } ? (Q extends null ? never : Q) : never;

/** Options carried by a call, with the parts a given route does not take omitted. */
type Options<T> = (PathParams<T> extends never ? { path?: undefined } : { path: PathParams<T> }) &
  (QueryParams<T> extends never ? { query?: undefined } : { query?: QueryParams<T> });

/**
 * Fills `{deviceId}`-style segments from the typed path object.
 *
 * Every value is URL-encoded. Asset numbers and QR values reach these routes
 * and both legitimately contain slashes and spaces, which would otherwise
 * silently become extra path segments.
 */
function fillPath(template: string, params: Record<string, unknown> | undefined): string {
  if (!params) {
    return template;
  }

  return template.replace(/\{([^}]+)\}/g, (_, name: string) => {
    const value = params[name];

    if (value === undefined || value === null) {
      throw new Error(`Route ${template} needs a value for {${name}}.`);
    }

    return encodeURIComponent(String(value));
  });
}

function toHttpParams(query: Record<string, unknown> | undefined): HttpParams | undefined {
  if (!query) {
    return undefined;
  }

  let params = new HttpParams();

  for (const [key, value] of Object.entries(query)) {
    // An absent filter and an empty one are different requests: `?status=` asks
    // for the blank status, which matches nothing. Undefined is dropped.
    if (value === undefined || value === null) {
      continue;
    }

    params = params.set(key, String(value));
  }

  return params;
}

/**
 * The single place the app talks HTTP.
 *
 * Thin on purpose. Nothing here reshapes a response: a client that renames
 * fields or derives a status becomes a second, undocumented copy of the
 * contract. Where a screen needs a different shape the screen computes it;
 * where the API's shape is wrong, the API is what changes.
 */
@Injectable({ providedIn: 'root' })
export class TypedHttp {
  private readonly http = inject(HttpClient);

  get<P extends PathsFor<'get'>>(
    path: P,
    options?: Options<Operation<P, 'get'>>,
  ): Observable<ResponseBody<Operation<P, 'get'>>> {
    return this.http.get(this.url(path, options), {
      params: toHttpParams(options?.query as Record<string, unknown> | undefined),
    }) as Observable<ResponseBody<Operation<P, 'get'>>>;
  }

  /**
   * Fetches a binary response.
   *
   * Separate from {@link get} because the default response type is JSON, and a
   * PDF read that way is parsed as text and arrives corrupt — a download that
   * opens to a broken file rather than an error anybody can act on.
   */
  getBlob<P extends PathsFor<'get'>>(
    path: P,
    options?: Options<Operation<P, 'get'>>,
  ): Observable<Blob> {
    return this.http.get(this.url(path, options), {
      params: toHttpParams(options?.query as Record<string, unknown> | undefined),
      responseType: 'blob',
    });
  }

  post<P extends PathsFor<'post'>>(
    path: P,
    body: RequestBody<Operation<P, 'post'>>,
    options?: Options<Operation<P, 'post'>>,
  ): Observable<ResponseBody<Operation<P, 'post'>>> {
    return this.http.post(this.url(path, options), body ?? {}, {
      params: toHttpParams(options?.query as Record<string, unknown> | undefined),
    }) as Observable<ResponseBody<Operation<P, 'post'>>>;
  }

  put<P extends PathsFor<'put'>>(
    path: P,
    body: RequestBody<Operation<P, 'put'>>,
    options?: Options<Operation<P, 'put'>>,
  ): Observable<ResponseBody<Operation<P, 'put'>>> {
    return this.http.put(this.url(path, options), body ?? {}, {
      params: toHttpParams(options?.query as Record<string, unknown> | undefined),
    }) as unknown as Observable<ResponseBody<Operation<P, 'put'>>>;
  }

  delete<P extends PathsFor<'delete'>>(
    path: P,
    options?: Options<Operation<P, 'delete'>>,
  ): Observable<ResponseBody<Operation<P, 'delete'>>> {
    return this.http.delete(this.url(path, options), {
      params: toHttpParams(options?.query as Record<string, unknown> | undefined),
    }) as unknown as Observable<ResponseBody<Operation<P, 'delete'>>>;
  }

  private url(path: string, options?: { path?: unknown }): string {
    return fillPath(path, options?.path as Record<string, unknown> | undefined);
  }
}

/** The response type of one route, for screens that need to name it. */
export type ApiResponse<P extends keyof Paths, M extends string> = ResponseBody<Operation<P, M>>;

/** The request body of one route. */
export type ApiRequest<P extends keyof Paths, M extends string> = RequestBody<Operation<P, M>>;
