# Layout

The folders here are the ones `docs/04FRONTENDANGULARDEVEXTREME.md` §1 defines. They are
empty on purpose — the skeleton is checked in so the first screen has nowhere wrong to go.

```
core/       singletons only: auth, capability guard, http interceptors, layout shell
shared/     dumb reusable UI, the DevExtreme wrappers, pipes, models
modules/    one folder per API module, named exactly as the module is named
```

## What goes inside a module folder

A module is not opened up until it has a screen. When it does, it takes this shape:

```
modules/allocations/
├─ allocations.routes.ts          # lazy-loaded via loadChildren, capability on the route
├─ data/                          # the ONLY place HttpClient appears
│  ├─ allocations.api.ts
│  └─ models/                     # one file per Request/Response, mirroring the API records
└─ features/                      # one folder per screen, named from the catalogue
   └─ branch-handover/
      ├─ branch-handover.page.ts      # standalone, OnPush
      ├─ branch-handover.page.html
      └─ branch-handover.store.ts     # signal store, all state and logic
```

One screen = one page + one store. No component over ~300 lines. No cross-module imports —
if two modules need the same thing it belongs in `shared/`, never sideways.

## Not built yet

`shared/ui/ams-grid`, `ams-form` and `ams-lookup` are the three wrappers everything else
goes through, and they bind to contracts the API does not expose yet (the DevExtreme load
contract, `ValidationProblemDetails` shapes, etag/412 handling). They land with the first
command slice, not before — see §3 and §4 of the standards for what they must own.

DevExtreme is not installed: it comes from the DevExpress private npm registry under the
Universal licence, not public npm. Configure `@devexpress:registry` with your token, then
add `devextreme` and `devextreme-angular` pinned **exact** at the 26.1.x the standards name.
Import per component (`devextreme-angular/ui/data-grid`) — never the barrel.
