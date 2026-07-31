/**
 * Build-time switches.
 *
 * `useMockApi` used to live here. It is gone: the API is complete, the mock
 * implementations have been deleted, and every call now goes to the real
 * server through the dev-server proxy (proxy.conf.json).
 */
export const environment = {
  production: false,
};
