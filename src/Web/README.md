# AMS web client

Angular 22 + DevExtreme 26. Standalone components, signals, zoneless.

## Running it

```bash
npm install
npm start          # http://localhost:1500
```

`prestart` and `prebuild` run two generators first:

- `devextreme:license` writes `src/devextreme-license.ts` from the DevExpress
  licence registered on the machine. The file is gitignored — a runtime key does
  not belong in source control — so a fresh clone needs the machine licence but
  no manual step.
- `theme:build` compiles `themes/*.scss` into `public/assets/themes/` and
  rewrites the result from px to rem. Never edit the compiled CSS; change the
  SCSS and rebuild.

## Ports

| | |
|---|---|
| Dev server | 1500 |
| API (proxied `/api` and `/health`) | 1600 |

These are the PTS ports minus 500, so both repositories can run side by side.

## Mock data

`src/environments/environment.ts` carries `useMockApi`. It is **true** by
default, because the AMS database has no migration applied yet and a client that
cannot be demonstrated cannot be reviewed.

Every typed client is an abstract class with two implementations — one over
`HttpClient`, one over an in-memory store seeded with the design prototype's
dataset. `core/api/api.providers.ts` binds all of them in one table, so flipping
the flag to `false` is the entire cutover; no screen knows which it holds.

Mock sign-ins: **vikram** (SuperAdmin, two-factor on — code `123456`), **anita**
(BranchAdmin), **suresh** (Technician), **kavitha** (Employee). Password `demo`.

## Layout

```
src/app/
  core/        auth, api clients, nav, theme, shell, toast
  shared/ui/   reusable components — inputs only, never global state
  features/    one folder per screen, lazily loaded
```

## Rules that are easy to break

- **Every interactive control is a DevExtreme component.** Raw `<input>`,
  `<select>`, `<textarea>` and `<button>` are not permitted, even with project
  CSS classes on them.
- **No hex colours in component styles.** Read the `--ams-*` tokens from
  `src/styles.scss` so both themes stay correct.
- **Every dimension in rem**, outside the reset in `styles.scss`.
- **Route guards check capabilities, never role names**, mirroring the server.
  They hide; the API is what enforces.

## Testing

```
npm test                 # the suite
npm run test:coverage    # the suite with the coverage gate
../../tools/Check-WebCoverage.ps1
```

Specs sit beside their subject as `*.spec.ts` and are named
`Method_Scenario_Expectation`. `src/app/testing/` holds the harness: stub API
clients that return real observables over an in-memory dataset, and a `render`
helper that mirrors the app — zoneless, real router, a session created through
`SessionService.signIn`.

Two limits worth knowing before writing a screen spec:

- **`dx-data-grid` renders no rows.** It measures itself before drawing and
  jsdom reports every element as zero-sized, so its body stays empty however
  long a spec waits. Assert through `gridData(fixture)`, which reads what was
  bound to the grid; the grid's own rendering is DevExtreme's to test.
- **Awaiting a loading state hangs.** `whenStable()` waits for the very request
  the loading state describes. Pass `settle: false` to `render` for those.

### The coverage gate

`coverageThresholds` in `angular.json` fails the run when unmet. The numbers
there are a **ratchet, not a target**: they sit at the currently measured floor
rather than at the 90% the backend holds, because many screens still have no
component spec. A gate set above reality is one somebody switches off; a gate at
the floor stops the number sliding backwards while the specs get written. Raise
it as they land — the target is 90 lines.

`coverageInclude` covers `src/app/**/*.ts`, which matters more than it looks.
Without it, vitest instruments only the files a test happens to import, so the
denominator grows every time a spec pulls in another screen and the percentage
is not comparable between two runs — it once read 75% against a partial slice
that was really 56% of the app. Covering everything makes the number mean "how
much of the app is tested" and keeps it honest as specs are added.

### Regenerating the API types

```
npm run api:types        # against a running API on :1600
```

`src/app/core/api/generated/ams-api.d.ts` is the only description of the
contract. `models.ts` aliases it, `TypedHttp` checks routes and bodies against
it at compile time, and `api-coverage.spec.ts` fails if the API grows an
endpoint no client calls.
