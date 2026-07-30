import { defineConfig } from 'vitest/config';

/*
 * Every DevExtreme component test needs this, not just this feature's.
 *
 * Vitest's Node test environment externalises dependencies by default — it
 * loads them with Node's own `import()` rather than passing them through
 * Vite's resolver, on the assumption that a package built for Node is fine to
 * import as-is. `devextreme`'s subpackages are directory imports resolved only
 * through their own `package.json` `main`/`module` fields, with no `exports`
 * map. Node's own ESM loader does not consult `main` for a bare directory
 * specifier — only Vite's resolver does — so externalised, the import throws
 * "Directory import '.../devextreme/common/...' is not supported".
 *
 * `server.deps.inline` forces Vite to process these packages instead, which
 * resolves them the same way `ng build` already does successfully.
 */
export default defineConfig({
  test: {
    server: {
      deps: {
        inline: [/devextreme/],
      },
    },
  },
});
