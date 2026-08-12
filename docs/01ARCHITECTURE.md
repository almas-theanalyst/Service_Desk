# AMS — 01 Architecture

**Stack:** MSSQL Server 2022 · .NET 10 · EF Core · Minimal API · Angular 20 + DevExtreme 26.x · Flutter (asset audits)
**Style:** Modular monolith · DDD · CQRS · Feature-based vertical slices · Schema-per-module
**Source of truth for the data model:** `AMS_Consolidated_Design_v2.sql` (Revision 2). The EF model must produce exactly that design.

---

## 1. The shape of the system

```
ams/
├─ src/
│  ├─ Ams.Api/                        # ONE host. Minimal API. Wires all modules.
│  │   ├─ Program.cs
│  │   └─ appsettings.json
│  ├─ Ams.SharedKernel/               # Result<T>, Error, IDispatcher, base types, NO business logic
│  ├─ Ams.Infrastructure/             # Cross-cutting: auth, outbox drain, file storage, clock
│  └─ Modules/
│     ├─ Ams.Modules.Identity/
│     ├─ Ams.Modules.Organization/
│     ├─ Ams.Modules.Assets/
│     ├─ Ams.Modules.Allocations/
│     ├─ Ams.Modules.Movements/
│     ├─ Ams.Modules.Transfers/
│     ├─ Ams.Modules.ServiceDesk/     # includes the approval workflow
│     ├─ Ams.Modules.ServiceLevel/
│     ├─ Ams.Modules.Contracts/
│     ├─ Ams.Modules.Verification/    # also serves the Flutter audit app
│     ├─ Ams.Modules.Discovery/
│     ├─ Ams.Modules.SapSync/
│     ├─ Ams.Modules.Notifications/
│     ├─ Ams.Modules.Audit/
│     ├─ Ams.Modules.DataImport/
│     └─ Ams.Modules.FieldAssets/
│  └─ Ams.Reporting/                  # read-only queries across modules (reports/dashboards)
├─ web/                               # Angular + DevExtreme 26.x (see 04)
├─ mobile/                            # Flutter audit app (see 05)
└─ docs/
```

One deployable API, sixteen module projects. A module maps 1:1 to a database schema.
**Deleting a module project must not break the build of any other module** — that is the test of the boundary.

## 2. Module rules (non-negotiable)

1. **Schema per module.** `Ams.Modules.Assets` owns schema `[Assets]` and nothing else.
2. **No cross-module references.** No project reference from one module to another. No EF navigation across schemas. Cross-module links hold the **id only** — exactly as the SQL design does (rule 2 of the schema).
3. **Modules talk through contracts.** Each module exposes a small `PublicApi/` folder of interfaces + DTOs registered in DI (e.g. `IAssetLookup.GetSnapshotAsync(assetId)`). Consumers depend on the contract, never the module.
4. **Same-transaction side effects use the timeline/outbox tables**, not events over the network. Writing an `AssetEvent` or an `EmailOutbox` row happens in the SAME `SaveChanges` as the change it describes (schema Section 3 / 13 rationale).
5. **Reporting is read-only.** `Ams.Reporting` may query views across schemas but never writes and never holds business rules.
6. **Authorisation is by capability**, never role name (`identity` module resolves the effective capability set; endpoints declare `.RequireCapability("handover.record")`).

## 3. Feature-based vertical slices (CQRS)

Every feature is a folder. Every file in the slice is separate — **one type per file, no shared "God" DTOs**:

```
Ams.Modules.Allocations/
├─ Domain/                            # entities, value objects, domain rules
│  ├─ AssetAllocation.cs
│  ├─ AssetHandover.cs
│  └─ ReturnCondition.cs              # value object over the CHECK list
├─ PublicApi/
│  └─ IAllocationLookup.cs
├─ Persistence/
│  ├─ AllocationsDbContext.cs
│  └─ Configurations/                 # one IEntityTypeConfiguration per entity
│     ├─ AssetAllocationConfiguration.cs
│     └─ AssetHandoverConfiguration.cs
└─ Features/
   ├─ AllocateAsset/                          # a COMMAND slice
   │  ├─ AllocateAssetCommand.cs              # the command (record)
   │  ├─ AllocateAssetRequest.cs              # wire-in DTO (bound from HTTP)
   │  ├─ AllocateAssetResponse.cs             # wire-out DTO
   │  ├─ AllocateAssetValidator.cs            # FluentValidation, validates the Request
   │  ├─ AllocateAssetHandler.cs              # the only place the work happens
   │  ├─ AllocateAssetMapper.cs               # Request→Command, Domain→Response
   │  └─ AllocateAssetEndpoint.cs             # Minimal API MapPost, one route
   ├─ HandoverToBranchStore/
   │  ├─ HandoverToBranchStoreCommand.cs
   │  ├─ HandoverToBranchStoreRequest.cs
   │  ├─ HandoverToBranchStoreResponse.cs
   │  ├─ HandoverToBranchStoreValidator.cs
   │  ├─ HandoverToBranchStoreHandler.cs
   │  └─ HandoverToBranchStoreEndpoint.cs
   └─ GetMyAssets/                            # a QUERY slice
      ├─ GetMyAssetsQuery.cs
      ├─ GetMyAssetsRequest.cs
      ├─ GetMyAssetsResponse.cs
      ├─ GetMyAssetsValidator.cs
      ├─ GetMyAssetsHandler.cs
      └─ GetMyAssetsEndpoint.cs
```

**Rules of the slice**

- `*Command.cs` / `*Query.cs` — an immutable `record`; commands mutate, queries never do. A slice is one or the other, never both.
- `*Request.cs` / `*Response.cs` — HTTP wire shapes only. Never expose a domain entity on the wire; never accept one from the wire.
- `*Validator.cs` — `AbstractValidator<TRequest>`. Shape/format checks only; **business invariants live in the domain/database** (e.g. one-holder-at-a-time is the filtered unique index, not a validator).
- `*Handler.cs` — `IRequestHandler<TCommand, Result<TResponse>>`. One handler per slice. The handler is the transaction boundary.
- `*Endpoint.cs` — Minimal API registration only: route, auth capability, versioning, `Results<Ok<...>, ValidationProblem, Conflict>` typed results. **No logic in endpoints.**
- A slice may not reference another slice's files. Shared logic moves DOWN into `Domain/`, never sideways.

## 4. Request pipeline

```
HTTP → Endpoint → Validate(Request) → Map → Dispatcher
     → [Logging → Capability check → UnitOfWork] → Handler → Result<T> → HTTP result
```

- Dispatcher: MediatR **or** a thin source-generated dispatcher — pick once, use everywhere.
- Pipeline behaviors (order matters): `LoggingBehavior` → `ValidationBehavior` → `AuthorizationBehavior` → `UnitOfWorkBehavior` (commands only).
- **Result pattern, not exceptions**, for expected failures: `Result<T>` with typed `Error(Code, Message)`. Exceptions are for bugs.
- Unique-index violations 2601/2627 are translated by the UnitOfWork behavior into `Error.Conflict` → HTTP 409 with a readable message (the schema is the concurrency law; the API translates it).
- `rowversion`/`SysStartTime` mismatches → HTTP 412 Precondition Failed.

## 5. API conventions

- Route shape: `/api/v1/{module}/{resource}` — e.g. `POST /api/v1/allocations/handovers`, `GET /api/v1/service-desk/tickets/{id}`.
- Endpoints grouped per module with `MapGroup("/api/v1/allocations").RequireAuthorization()`; each module contributes an `IModule.MapEndpoints(IEndpointRouteBuilder)` discovered at startup.
- Verbs: POST = command that creates, PUT = full replace, PATCH = never (use explicit commands: `POST .../tickets/{id}/hold`), DELETE only where the catalogue says delete exists (soft delete).
- Every list endpoint supports the **DevExtreme load contract** (skip/take/sort/filter/group) via a shared `DataSourceLoad` binding in `SharedKernel` — grids stay server-side.
- Idempotency: commands that can be retried carry a client GUID (`ClientDecisionId` pattern from the approval design).
- Time: API speaks **UTC ISO-8601 only**. Wall-clock branch times are `HH:mm` strings + the branch `TimeZoneId`, exactly as stored.

## 6. Background work

Hosted services in `Ams.Infrastructure`, one per job, each idempotent because the **database** makes it so (unique indexes, watermarks):
SLA minute monitor · scheduled-intake opener · escalation firer · contract reminder daily job · scheduled-field-change applier · email outbox drainer · SAP sync · stale-agent alert.
Jobs read configuration from tables, never from code (schema Section 8/9 rationale).

## 7. Testing strategy

- **Domain**: pure unit tests, no database.
- **Handlers**: integration tests against SQL Server in Testcontainers, running the real Revision 2 script — filtered-index and CHECK behavior is part of the spec, so mocks are forbidden here.
- **Contract tests** per module PublicApi.
- **Architecture tests** (NetArchTest): no module→module reference, no domain→persistence reference, every Features folder contains only the seven allowed file suffixes.

## 8. The five documents

| Doc | Owns |
|---|---|
| 01-ARCHITECTURE.md | this file — boundaries, slices, pipeline |
| 02-BACKEND-CODING-STANDARDS.md | C#/.NET 10 rules, naming, Result, validation, DI |
| 03-DATABASE-EFCORE-STANDARDS.md | MSSQL + EF Core mapping of Revision 2, migrations, concurrency |
| 04-FRONTEND-ANGULAR-DEVEXTREME.md | Angular + DevExtreme 26.x structure and rules |
| 05-FLUTTER-MOBILE-AUDIT.md | the offline-first Flutter audit app |

A rule stated in one document is not repeated in another; the more specific document wins on conflict, and this one wins on boundaries.
