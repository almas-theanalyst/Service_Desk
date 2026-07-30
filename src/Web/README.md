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
