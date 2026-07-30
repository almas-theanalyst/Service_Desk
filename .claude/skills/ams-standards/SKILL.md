---
name: ams-standards
description: AMS coding standards and architecture rules. Load before writing or reviewing any code in this repository — C#, SQL, Angular, or Dart. Covers module boundaries, naming, time handling, branch scoping, RBAC and MFA rules, DevExtreme usage, testing expectations, and banned patterns.
---

# AMS Coding Standards

Authoritative rules for this repository. `docs/ARCHITECTURE.md` explains *why*; this file states *what to do*. Where they disagree, the architecture document wins and this file should be corrected.

**Read this before writing code.** The rules exist because the alternative failed somewhere real, not for tidiness.

---

## 1. Non-negotiables

Six rules. Breaking any of them causes silent, expensive defects rather than visible ones.

| # | Rule | Why |
|---|---|---|
| 1 | **Never call `DateTime.Now` / `UtcNow` / `Today` directly.** Inject `IClock`. | Every `datetime2` in the schema is UTC. `DateTime.Now` writes server-local time into a UTC column and the drift is invisible until a report is wrong. "Expires in 13 days" is a local-calendar question — use `IClock.Today`, never `UtcNow.Date`. |
| 2 | **Never use `double` or `float` for money or percentages.** Use `decimal`. | Purchase cost feeds SAP financial postings; agent health percentages are compared against alert thresholds. Binary floating point loses precision on totals. |
| 3 | **Always parse and format with `CultureInfo.InvariantCulture`.** | SAP sends decimals as strings. Locale-dependent parsing silently misreads purchase values. |
| 4 | **Never let a module reach into another module's internals.** Cross-module access goes through `Contracts/` only. | An architecture test enforces this. A boundary nobody checks will not exist in six months. |
| 5 | **Every state change that moves an asset also appends an `AssetEvent`, in the same transaction.** Go through `IAssetStateWrites`. | A timeline that can disagree with the row it describes is worse than no timeline, because it is believed. |
| 6 | **Authorise on capabilities, never on role names.** `.RequireCapability(Capabilities.X)`. | A user holds many roles and an administrator can move a capability between roles. Code that tests `role == "BranchAdmin"` silently ignores both. |

The build enforces 1–3 via `BannedSymbols.txt` and analyzers. If a rule blocks you, that is the rule working — solve the underlying problem rather than suppressing the diagnostic.

---

## 2. Project structure

```
src/Backend/AMS.Api/        all modules + HTTP host
src/Backend/AMS.Worker/     thin host, Windows Service, Hangfire jobs
src/Web/                    Angular 22 + DevExtreme 26
src/Mobile/ams_mobile/      Flutter — physical verification
tools/AssetDiscoveryAgent/  .NET Worker Service on each PC
tests/                      unit, integration
```

**Two backend projects, not five.** A modular monolith split by *module*, not by technical layer.

### Module layout

```
Modules/<ModuleName>/
├─ Domain/           entities, enums, invariants
├─ Data/             EF configurations, module services, published-port implementations
├─ Contracts/        the ONLY thing other modules may reference
├─ Features/
│  └─ <UseCase>/     endpoint, request/response records — one folder
└─ <ModuleName>Module.cs
```

**One feature = one folder.** Everything a use case needs lives together. Adding a feature means adding a folder; `Program.cs` never changes.

### Module boundary rules

1. No cross-module entity navigation properties.
2. Cross-module **reads** go through an interface published in the owning module's `Contracts/`.
3. Cross-module **writes** go through the owning module's published port, which enlists in the caller's transaction and never calls `SaveChanges` itself.
4. One database schema per module. Foreign keys across schemas hold ids only — no navigation property, no `HasOne` to another schema's entity.

Existing ports, for reference:

| Port | Owner | Used by |
|---|---|---|
| `ILocationLookup`, `IEmployeeLookup`, `IVendorLookup` | Organization | everyone |
| `IAssetDescriptorReads` | Assets | every list screen outside Assets |
| `IAssetHoldingReads` | Assets | Organization |
| `IAssetStateWrites` | Assets | Allocations, Movements, Transfers, Verification, Discovery |

Ports are **batched**. `DescribeAsync(IReadOnlyCollection<int>)`, never `DescribeAsync(int)` called in a loop — the difference is invisible on demo data and crippling on real data.

---

## 3. Do not use

| Banned | Use instead | Why |
|---|---|---|
| MediatR | Handlers registered directly in DI, injected into endpoints | Paid licence; the indirection buys nothing at this size |
| AutoMapper | Hand-written mapping | Paid licence; explicit mapping is debuggable |
| Repository pattern over EF Core | `AmsDbContext` directly in handlers | EF Core is already the abstraction |
| `Task.Run` for background work | A Hangfire job in `AMS.Worker` | Fire-and-forget is lost on app-pool recycle |
| `.Result` / `.Wait()` | `await` | Deadlocks under load |
| Magic strings for capabilities | Constants on `Capabilities` | Typos silently grant or deny access |
| `Environment.GetEnvironmentVariable` | `IOptions<T>` bound at startup | Configuration is validated once, at startup |
| Counting rows to make a number | A database sequence | Read-then-write races produce duplicate ticket numbers |

---

## 4. C# conventions

Enforced by `.editorconfig`; these are the ones worth knowing before you hit the error.

- **File-scoped namespaces** matching the project: `namespace AMS.Api.Modules.Assets;` (projects and namespaces keep the `AMS` acronym; types use Pascal, e.g. `AmsDbContext`).
- **Explicit `var` rules:** `var` only when the type is apparent (`new`, casts, anonymous types). Explicit type otherwise.
- **Private fields `_camelCase`**, constants `PascalCase`, async methods end in `Async`.
- **Braces always.** **No `this.`** qualification. **`readonly`** wherever a field is not reassigned.
- **Primary constructors** preferred for handlers and services. **`sealed`** by default.
- **`CancellationToken`** on every async method that does I/O, forwarded all the way down, and `.ConfigureAwait(false)` on every await in library code.
- **XML docs:** either document *every* parameter of a record or *none* — a partial `<param>` set is `CS1573`, which is an error here.

### Nullability

Nullable reference types are enabled and the warnings are errors. Do not use `!` to silence the compiler — if a value can be null, handle it; if it cannot, express that in the type. (`!` on an EF navigation inside a projection is the one accepted use, because EF never materialises it.)

### Result handling

Endpoints return `Results<Ok<T>, ProblemHttpResult>` and translate expected failures into problem details. Exceptions are for genuinely exceptional conditions.

**Not-found and not-permitted return the same response.** Whether a record exists at a branch the caller cannot see is itself information.

---

## 5. Database conventions

**PascalCase throughout** — schemas, tables, columns, keys, indexes. No `dbo`, no underscores in identifiers, no prefixes.

| Object | Convention | Example |
|---|---|---|
| Schema | Matches the code module | `Assets`, `Allocations`, `ServiceDesk` |
| Table | PascalCase, **singular** | `Assets.Asset` |
| Column | PascalCase | `CurrentEmployeeId` |
| Primary key | `Id` | `Id` |
| Foreign key | `<Entity>Id` | `AssetId` |
| Constraints | `CK_` + table + rule | `CK_Asset_CalibrationWindow` |
| Indexes | `IX_` / `UX_` + table + purpose | `UX_AssetAllocation_OneActivePerAsset` |
| Boolean | `Is` / `Has` prefix | `IsDeleted`, `HasAllBranches` |
| Timestamp | `<Event>OnUtc` | `ReturnRequestedOnUtc` |

**Singular table names** keep entity, table and class identical, so EF needs no name mapping — only `ToTable(name, schema)`.

### Rules that are easy to get wrong

- **Filtered unique indexes** wherever the column is usually null. Unfiltered, every null collides. Every `UX_*_OneActive*` index in this repo is filtered.
- **Business rules that must survive concurrency go in the database**, not in a read-then-write check. `UX_AssetAllocation_OneActivePerAsset` is the model: catch SQL error 2601/2627 and translate to a readable 409.
- **`rowversion` on every table a user can edit concurrently.** Map with `.IsRowVersion()`, catch `DbUpdateConcurrencyException`, prompt reload.
- **Soft delete** via `ISoftDeletable`; the global query filter is applied by convention in `AmsDbContext` — never add a manual `Where(x => !x.IsDeleted)`.
- **Computed properties** (`AllocationStatus`, `LocationId` on movements/transfers) must be `builder.Ignore(...)`. They cannot be used in a SQL `Where`; filter on the underlying columns instead.
- **Check constraints also guard the SAP inbound path**, which does not come through the API. Anything the API validates *and* SAP can write needs both.

### Migrations

EF Core migrations for development; **generate idempotent SQL scripts** for deployment. `ApplyAmsMigrationsAsync` migrates in Development and refuses to start elsewhere if the database is behind. Never run `dotnet ef database update` against production.

`docs/schema/AssetManagement_Schema_v2.sql` is the **column and constraint reference**, not the DDL that runs. The live schema is code-first with module schemas.

---

## 6. Security rules

- **Capabilities, not roles**, at every endpoint (non-negotiable 6).
- **Branch scoping is explicit**: `.InCallerBranches(caller)` on every branch-scoped read. Not a global query filter — reach depends on the caller, and a model-level filter reading request state behaves differently in background jobs where there is no caller.
- **"My" endpoints read the employee id from the token**, never from a query parameter. `/allocations/mine` that accepts an id is `/allocations/anyones`.
- **Password hashing** via `IPasswordHasher<object>`; recovery codes are hashed the same way.
- **MFA secrets** are encrypted with data protection, purpose-scoped to `AMS.Identity.MfaSecret`.
- **The MFA challenge token has its own audience.** Never widen it. An endpoint that forgets to check a flag would be a complete bypass; a distinct audience makes the bearer middleware reject it everywhere by default.
- **Credential endpoints carry the `credentials` rate-limit policy.**
- **Never log a secret**, and never let one into `AssetFieldAudit` — the interceptor's `ExcludedFields` set is the guard; add to it when you add a secret column.

---

## 7. Angular conventions

Verified against Angular v22.

- **Standalone components.** No NgModules. **Signals** for state; `httpResource()` for server reads.
- **Zoneless** — `zone.js` must not be present. **`OnPush`** is the v22 default; do not set change detection explicitly without a reason worth writing down.
- **New control flow** (`@if` / `@for` / `@defer`), never the legacy structural directives.
- **`inject()`** over constructor injection.
- **Typed API client generated from OpenAPI** — never hand-write HTTP services.
- **Route guards check capabilities**, mirroring the server. The client hides what the server would refuse; it does not enforce anything.

### Controls — DevExtreme only, no exceptions

**Every interactive control is a DevExtreme component.** Raw `<input>`, `<select>`, `<textarea>` and `<button>` are not permitted, *even with project CSS classes on them*.

| Need | Use |
|---|---|
| Text | `dx-text-box` |
| Number, currency | `dx-number-box` |
| Dropdown, lookup | `dx-select-box` / `dx-lookup` |
| Multi-select | `dx-tag-box` |
| Date | `dx-date-box` |
| Checkbox | `dx-check-box` |
| Segmented choice | `dx-button-group` |
| Action | `dx-button` |
| Form layout | `dx-form` |
| Grid, pivot, chart | `dx-data-grid`, `dx-pivot-grid`, `dx-chart` |
| Modal | `dx-popup` |
| Side panel | `dx-drawer` |
| Toast | `dx-toast` |
| Validation | `dx-validator` |

Project CSS styles **layout, spacing and surfaces** — never control internals.

If something in scope has no DevExtreme equivalent, raise it rather than hand-rolling a replacement.

### Reusable components

Anything used on more than one screen lives in `src/app/shared/ui/` and takes inputs, not global state. The design marks these explicitly. At minimum: `KpiCard`, `StatusChip`, `PriorityDot`, `PageHeader`, `SegmentedFilter`, `EntityGrid`, `EventTimeline`, `ApprovalCard`, `AssetCard`, `EmptyState`, `ConfirmDialog`.

### Theme

| | |
|---|---|
| Brand red | `#C8102E` |
| Ink / muted / line | `#191817` / `#8B857D` / `#EBE8E3` |
| Page background | `#F7F5F2` |
| Display font | Space Grotesk |
| Body font | IBM Plex Sans |
| Mono (numbers, codes) | IBM Plex Mono |

- **Never hardcode a hex in component CSS.** Read `var(--dx-color-*)` or the project tokens so both themes stay correct.
- **Never edit compiled theme CSS.** Change the SCSS and rebuild.
- **Never set `palette=` on a chart.** Series colours come from the registered palette.
- **The brand is chrome, not data.** Logo, nav selection, buttons, focus — never the leading chart series.
- **Every dimension in `rem`.** No pixel values outside the CSS reset.

---

## 8. Testing

Prioritise by what fails expensively, not by coverage percentage — then cover exhaustively anyway, because the cheap tests are the ones that catch the regressions.

| Priority | Area |
|---|---|
| 1 | Capability resolution — role union, per-user grant, per-user deny, precedence |
| 2 | Branch scoping — every scoped read, including the all-branches flag |
| 3 | The transactional paths: allocate, return, receive, complete transfer |
| 4 | Concurrency and idempotency — the one-active-allocation index, duplicate reminders |
| 5 | MFA — enrollment, drift window, recovery code single use, challenge audience |
| 6 | Module boundary architecture tests |

**Every endpoint needs both halves.** A test suite with only happy paths tells you the code runs, not that it is right. For each endpoint assert: success; not-found; forbidden-reads-as-not-found; conflicting state; invalid input; and, where the state machine allows it, the already-done case.

- **Unit tests** — no database, no clock, no I/O. Inject a fake `IClock`.
- **Integration tests** — `WebApplicationFactory` + SQL LocalDB, real EF, each test in a rolled-back transaction.
- **Architecture tests** — NetArchTest asserting no module references another module's `Domain` or `Data` namespace.

Test names state the behaviour:
`ApproveAllocation_WhenAssetAlreadyAllocated_ReturnsConflict`.

---

## 9. Git

- **Never add `Co-Authored-By` trailers**, and never mention Claude, Anthropic or AI assistance in commit messages, PR text, branch names or code comments.
- Imperative mood subject, under ~72 characters, no trailing period.
- Body explains **why**, not what the diff already shows.
- Commit each completed unit; keep the build green at every commit.

---

## 10. When a rule blocks you

The analyzers are strict on purpose. Before suppressing anything:

1. **Is the rule right and the code wrong?** Usually. Fix the code.
2. **Is this a genuine exception?** Suppress narrowly, at the smallest scope, with a comment explaining why — never file-wide or project-wide. The two in this repo (`RS0030` in `SystemClock`, `CA5350` in `TotpService`) are the pattern to follow.
3. **Is the rule wrong for this project?** Change `.editorconfig` and say so, so the decision applies everywhere and is visible in review.

Never disable `TreatWarningsAsErrors`, and never add a blanket `NoWarn`.
