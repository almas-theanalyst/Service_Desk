import { readFileSync } from 'node:fs';
import { join } from 'node:path';

import { describe, expect, it } from 'vitest';

/** The two files compared, read as text. Node types are enabled for specs only. */
const API_ROOT = join(process.cwd(), 'src', 'app', 'core', 'api');

const contractSource = readFileSync(join(API_ROOT, 'generated', 'ams-api.d.ts'), 'utf8');
const clientSource = readFileSync(join(API_ROOT, 'http', 'http-clients.ts'), 'utf8');

/**
 * Which endpoints the web app actually calls.
 *
 * The app once shipped with a quarter of its client addressing routes that had
 * never existed, while eighty-nine real endpoints had no caller. The compiler
 * closed the first half — a wrong route no longer builds. This closes the
 * second: an endpoint nobody wired is now listed here or the test fails.
 *
 * That makes the remaining debt a number somebody can read rather than a
 * guess. Wiring a screen means deleting a line from {@link UNWIRED}; adding an
 * endpoint to the API without wiring it means adding one, deliberately, with a
 * reason.
 */
/**
 * Endpoints that are deliberately never called from a browser.
 *
 * Not debt — these are machine-to-machine. The discovery agent posts them from
 * a Windows service using a revocable API key, not a user's bearer token, so a
 * screen calling them would have nothing to authenticate with.
 */
const NEVER_WEB_FACING: readonly string[] = [
  'post /api/agent/inventory',
  'post /api/agent/heartbeat',
];

/**
 * Endpoints with no client method yet.
 *
 * Each is a screen that has not been built. The list only shrinks: an addition
 * here needs a reason in review, and the alternative — leaving them
 * undocumented — is how the app came to have eighty-nine unused endpoints
 * without anybody noticing.
 */
const UNWIRED: readonly string[] = [
  // Editing an asset. asset.edit exists on the server and the register is
  // create-only, so a typo in an asset name cannot be corrected from the web.
  'put /api/assets/{assetId}',
  'get /api/assets/{assetId}/custom-values',
  'put /api/assets/{assetId}/custom-values',

  // Correcting a contract. The dialog is create-only; renew exists.
  'put /api/contracts/{contractId}',
  'delete /api/contracts/{contractId}',

  // Creating a shipment. The movements screen can only receive one.
  'post /api/movements',

  // Master-data corrections. The bulk of this data arrives from SAP and the HR
  // feed, but the server exposes correction endpoints under organization.edit.
  'post /api/organization/vendors',
  'put /api/organization/vendors/{vendorId}',
  'post /api/organization/employees',
  'put /api/organization/employees/{employeeId}',
  'post /api/organization/employees/{employeeId}/deactivate',
  'put /api/organization/locations/{locationId}',
  'post /api/organization/applications',
];

/** `get /api/assets/{assetId}` for every operation in the generated contract. */
function operationsInContract(): Set<string> {
  const paths = contractSource.slice(
    contractSource.indexOf('export interface paths'),
    contractSource.indexOf('export type webhooks'),
  );

  const operations = new Set<string>();

  // Each route is a quoted key followed by a block naming the verbs it serves.
  // A verb assigned `never` is one the route does not have.
  const routes = [...paths.matchAll(/^    "(\/[^"]+)": \{$([\s\S]*?)^    \};$/gm)];

  for (const [, route, body] of routes) {
    for (const [, verb] of body.matchAll(/^        (get|put|post|delete|patch)\??: (.+)$/gm)) {
      const declaration = body.match(new RegExp(`^        ${verb}\\??: (.+)$`, 'm'))?.[1] ?? '';

      if (!declaration.startsWith('never')) {
        operations.add(`${verb} ${route}`);
      }
    }
  }

  return operations;
}

/** Every route the clients call, as `verb /api/...`. */
function operationsInClients(): Set<string> {
  const calls = new Set<string>();

  // Two shapes to match. Most calls go through TypedHttp as
  // `.post('/api/...')`; the multipart photo upload goes through HttpClient
  // directly as `.post<PhotoUploadResponse>('/api/...')`, because the generated
  // request types do not describe form data. The optional type argument is what
  // the first version of this parser missed — and the miss showed up as a real
  // endpoint looking unwired, which is exactly the alarm it should raise.
  for (const [, verb, route] of clientSource.matchAll(
    /\.(get|put|post|delete|patch)(?:<[^>]*>)?\(\s*'(\/api\/[^']*)'/g,
  )) {
    calls.add(`${verb} ${route}`);
  }

  return calls;
}

describe('API surface', () => {
  const contract = operationsInContract();
  const clients = operationsInClients();

  it('EveryOperation_HasAClientMethodOrIsListedAsUnwired', () => {
    const accountedFor = new Set([...clients, ...NEVER_WEB_FACING, ...UNWIRED]);

    const unaccounted = [...contract].filter((operation) => !accountedFor.has(operation)).sort();

    expect(
      unaccounted,
      'Wire these, or add them to UNWIRED with a reason.',
    ).toEqual([]);
  });

  it('EveryClientCall_ExistsInTheGeneratedContract', () => {
    // The compiler already refuses an unknown route, so this only fires if the
    // parsing above drifts from what TypeScript sees — which would make the
    // first assertion quietly meaningless.
    const unknown = [...clients].filter((operation) => !contract.has(operation)).sort();

    expect(unknown).toEqual([]);
  });

  it('UnwiredList_ContainsNothingAlreadyWired', () => {
    // A stale entry here hides a real gap: the count would look smaller than it
    // is, which is the failure this whole test exists to prevent.
    const stale = UNWIRED.filter((operation) => clients.has(operation)).sort();

    expect(stale, 'These are wired now — delete them from UNWIRED.').toEqual([]);
  });

  it('ExclusionList_ContainsNothingAlreadyWired', () => {
    const stale = NEVER_WEB_FACING.filter((operation) => clients.has(operation)).sort();

    expect(stale).toEqual([]);
  });

  it('Contract_ParsesToAPlausibleNumberOfOperations', () => {
    // A parsing change that silently matched nothing would make every
    // assertion above pass against an empty set.
    expect(contract.size).toBeGreaterThan(100);
    expect(clients.size).toBeGreaterThan(100);
  });
});
