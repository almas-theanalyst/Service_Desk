/**
 * Build-time switches.
 *
 * `useMockApi` is the only one that changes behaviour rather than verbosity.
 * The AMS database has no migration applied yet, so the live API cannot serve a
 * single list — and a client that cannot be demonstrated cannot be reviewed.
 * Every typed client therefore has two implementations behind one abstract
 * class, and this flag picks which is provided (`core/api/api.providers.ts`).
 *
 * The flag switches the *provider*, never the call sites: no screen knows which
 * implementation it holds, so flipping this to `false` is the whole cutover.
 */
export const environment = {
  production: false,

  /** `false` sends every call to the real API through the dev-server proxy. */
  useMockApi: true,

  /** Simulated round-trip for the mock, so loading states are real on a demo. */
  mockLatencyMs: 220,
};
