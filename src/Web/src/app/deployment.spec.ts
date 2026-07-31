import { readFileSync } from 'node:fs';
import { join } from 'node:path';

import { describe, expect, it } from 'vitest';

/**
 * Read from disk rather than imported: the build compiles with esbuild, which
 * has no loader for a `.config` file and no `?raw` suffix. The test runner is
 * still Node, so reading it is both simpler and closer to what IIS does.
 */
const webConfig = readFileSync(join(process.cwd(), 'public', 'web.config'), 'utf8');

/**
 * The IIS configuration, which nothing else would notice the loss of.
 *
 * It looks like boilerplate and it is not. Without the rewrite rule the
 * application works perfectly while you navigate — the router handles those
 * transitions in the browser — and returns 404 the moment somebody refreshes,
 * opens a bookmark, or follows a link from an email. That is a failure which
 * appears to users and not to whoever tested the deployment, so it is worth a
 * test that fails in the repository instead.
 *
 * Asserted as text rather than parsed, because what matters is that specific
 * lines are present and a schema-valid file with the rule deleted would satisfy
 * any structural check.
 */
describe('web.config', () => {
  it('IsCopiedIntoTheBuildOutput', () => {
    // It lives in public/, which the build copies wholesale. Anywhere else and
    // publishing becomes a file copy plus something to remember.
    expect(webConfig.length).toBeGreaterThan(0);
  });

  it('RewritesUnknownPathsToIndex', () => {
    expect(webConfig).toContain('<rewrite>');
    expect(webConfig).toContain('url="/index.html"');
  });

  it('ServesRealFilesAsThemselves', () => {
    // Without both negated conditions the rule swallows every asset request and
    // the page loads index.html where it expected JavaScript.
    expect(webConfig).toContain('matchType="IsFile" negate="true"');
    expect(webConfig).toContain('matchType="IsDirectory" negate="true"');
  });

  it('LeavesApiRequestsAlone', () => {
    // Only matters once this site shares a host name with the API, which is the
    // usual next step when somebody wants one certificate. Without it every API
    // call is answered with the HTML of index.html and the client reports a
    // JSON parse error rather than a routing problem.
    expect(webConfig).toContain('^/api(/|$)');
  });

  it('DoesNotCacheIndexHtml', () => {
    // Every other file is fingerprinted and immutable; this one is the map to
    // them. A stale copy points a browser at chunks that no longer exist, which
    // presents as a blank page after a deploy and is fixed only by a hard
    // refresh nobody thinks to try.
    expect(webConfig).toContain('<location path="index.html">');
    expect(webConfig).toContain('cacheControlMode="DisableCache"');
  });

  it('KnowsTheTypesTheBuildEmits', () => {
    // IIS refuses to serve a type it does not know, so a missing entry is a 404
    // on a file plainly present on disk.
    for (const extension of ['.json', '.webmanifest', '.woff2', '.svg']) {
      expect(webConfig, extension).toContain(`fileExtension="${extension}"`);
    }
  });

  it('SendsTheHeadersTheApiCannotSendForIt', () => {
    // The API sets its own; these cover the documents IIS serves.
    expect(webConfig).toContain('X-Content-Type-Options');
    expect(webConfig).toContain('X-Frame-Options');
  });
});
