# AMS — 03 Database & EF Core Standards (MSSQL + EF Core, Revision 2)

The target design is `AMS_Consolidated_Design_v2.sql`. The EF model is the source of truth for deployment (migrations), and **the migrations must produce exactly that script's design**. When code and script disagree, fix whichever is wrong *by decision*, never by drift — the script is the reviewed reference.

---

## 1. Database rules (inherited from the design, restated for code)

1. One schema per module; a table lives in exactly one schema.
2. **No FKs across schemas.** Cross-module columns are ids only — in EF that means **no navigation property across modules**, ever.
3. Singular PascalCase tables, PK `Id`, FK `{Entity}Id`.
4. Instants are `datetime2` UTC named `*OnUtc`. Local wall-clock times are `time(0)` + the location's `TimeZoneId`. The API and EF never convert; the SLA service converts once at the edge.
5. Money/percentages are `decimal`, never float/double.
6. Concurrency-critical business rules are **filtered unique indexes** (one active allocation per asset, one pending approval instance, one default team…). Application code catches SqlException 2601/2627 and returns 409 — it does not pre-check with a read.
7. Concurrency tokens: `rowversion` on editable tables — **except the five system-versioned tables** (`Employee`, `Asset`, `Contract`, `SlaPolicy`, `LocationOperationalHour`), where SQL Server forbids rowversion; they use `SysStartTime` (R2-1).
8. Booleans `Is/Has`; soft delete is `IsDeleted` — soft-deleted rows are filtered in queries, not by a global filter on modules where background jobs must see them.

## 2. DbContext per module

```csharp
public sealed class AllocationsDbContext(DbContextOptions<AllocationsDbContext> options) : DbContext(options)
{
    public DbSet<AssetAllocation> Allocations => Set<AssetAllocation>();
    public DbSet<AssetHandover>  Handovers   => Set<AssetHandover>();

    // The parameter MUST be named modelBuilder: CA1725 requires an override to
    // keep the base class's parameter names, and the build treats it as an error.
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("Allocations");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AllocationsDbContext).Assembly);
    }
}
```

- One DbContext per module, `HasDefaultSchema` set, configurations discovered from the module assembly only.
- All contexts share one connection string and one migrations history table **per module**, so modules migrate independently. The table is named `__EFMigrationsHistory` in every module and separated by **schema**, not by suffix: `MigrationsHistoryTable("__EFMigrationsHistory", "Allocations")` produces `[Allocations].[__EFMigrationsHistory]`.
- `SaveChanges` interceptors registered centrally: audit field interceptor (with the secrets exclusion set), `CreatedOnUtc/ModifiedOnUtc/CreatedBy/ModifiedBy` stamping interceptor.
- **All module contexts in a request share one `DbConnection`**, registered scoped, so a command that touches two modules commits atomically without MSDTC (01 rule 4a). Register the connection, not just the connection string, and build every context with `UseSqlServer(sharedConnection)`. `UnitOfWorkBehavior` calls `ctx.Database.UseTransaction(tx)` on each context it resolves. A context that opens its own connection breaks atomicity silently — the architecture test asserts every module registration takes the shared connection.

## 3. Entity configuration — one file per entity, mirrors the script

```csharp
public sealed class AssetHandoverConfiguration : IEntityTypeConfiguration<AssetHandover>
{
    public void Configure(EntityTypeBuilder<AssetHandover> e)
    {
        e.ToTable("AssetHandover", t =>
        {
            t.HasCheckConstraint("CK_AssetHandover_Status",
                "[Status] IN (N'HandedOver', N'InTransitToHo', N'ReceivedAtHo', N'Cancelled')");
            // …every CHECK from the script, verbatim
        });
        e.Property(x => x.Status).HasMaxLength(30).HasConversion<string>();
        e.Property(x => x.Remarks).HasMaxLength(500).IsRequired();
        e.Property(x => x.RowVersion).IsRowVersion();
        e.HasIndex(x => x.AssetId)
         .IsUnique()
         .HasFilter("[Status] = N'HandedOver'")
         .HasDatabaseName("UX_AssetHandover_OneOpenPerAsset");
        // FK only because AssetAllocation is the SAME schema:
        e.HasOne<AssetAllocation>().WithMany()
         .HasForeignKey(x => x.AllocationId).OnDelete(DeleteBehavior.NoAction);
        // AssetId, FromEmployeeId, BranchLocationId: plain int columns. NO navigation. NO FK.
    }
}
```

Standards:

- **Every** max length, CHECK, default, filtered index and FK from the script appears in configuration with the **same constraint/index name**. Diff `dotnet ef migrations script` output against the reference script per release.
- String enums map via conversion to the exact CHECK literals.
- Sequences: `b.HasSequence<long>("RequestNumberSequence", "ServiceDesk");` and number formatting happens in the handler, not the DB.
- Decimals: `HasPrecision(18, 2)` (money) / `(18, 4)` (custom values) / `(9, 6)` (GPS) / `(5, 2)` (health).

## 4. Temporal tables & concurrency (R2-1)

```csharp
e.ToTable("Asset", tb => tb.IsTemporal(t =>
{
    t.HasPeriodStart("SysStartTime");
    t.HasPeriodEnd("SysEndTime");
    t.UseHistoryTable("AssetHistory", "Assets");
}));
e.Property<DateTime>("SysStartTime").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();
```

- The five temporal tables have **no RowVersion property**; `SysStartTime` is the concurrency token. Everything else editable maps `IsRowVersion()`.
- Both tokens flow to the client as an opaque base64 `etag` on responses; commands carry it back; mismatch → 412.
- History queries use `TemporalAsOf(...)` — the `history.view` capability gates the endpoints that expose it.

**This mapping was a gate, and it passed.** Proven against SQL Server 2022 Express with EF Core 10.0.11, in `tests/AMS.PersistenceGates.Tests/GateA_TemporalConcurrency.cs`. All four questions were asked before a single one of the eighty-seven entity configurations was written:

| | Question | Result |
|---|---|---|
| 1 | an update against a stale `SysStartTime` throws `DbUpdateConcurrencyException` | passes |
| 2 | an update against a fresh one succeeds | passes |
| 3 | after `SaveChanges`, the tracked `SysStartTime` is the value SQL Server wrote, not the one loaded | passes |
| 4 | two updates to the same row inside one transaction both succeed | passes |

Test 4 was expected to be the difficult one: SQL Server stamps `SysStartTime` from the *transaction* start, so both updates see the same value. It works precisely because of test 3 — EF re-reads the period column after each `SaveChanges`, so the second update's `WHERE` carries the value the row actually holds, and matches.

Those tests are committed and run in CI. **Do not delete them when the Assets module is built** — they are the evidence for R2-1, and the day EF Core changes how it handles period columns, this is what will say so.

Had any of them failed, the fallback was a plain `[ConcurrencyStamp] uniqueidentifier NOT NULL` on those five tables. It is not needed, and should not be added.

## 5. Migrations discipline

- One migration per PR, named `{yyyyMMdd}_{Module}_{WhatChanged}`; never edit an applied migration.
- `dotnet ef migrations script --idempotent` output is the deployment artifact; CI compares a fresh migrate-from-zero database with a fresh run of `AMS_Consolidated_Design_v2.sql` (schema-compare must be empty except the history tables' EF bookkeeping).
- Seed/reference data (Section 17 of the script — statuses, regions, SLA policies, reminder windows, capabilities) is applied by an idempotent startup seeder that mirrors the script's guarded inserts. Seeds never overwrite admin edits.
- Renames use explicit `RenameColumn/RenameTable` — never drop-and-create for a table with data.

## 6. Query standards

- Reads: `AsNoTracking()` + `Select` projection into the Response type. No entity ever crosses a module or wire boundary.
- Writes: load the aggregate tracked, mutate via domain methods, one `SaveChangesAsync`.
- **No `FromSqlRaw` with interpolated user input**; parameterised always. Raw SQL is allowed only in `AMS.Reporting` and in SLA/calendar computations where set-based SQL beats LINQ — each raw query lives in its own file with a test.
- N+1 is a review-blocker; cross-schema "joins" in reporting go through views created in a dedicated `Reporting` migration set.
- Pagination hits the filtered indexes the script provides (e.g. the SLA queue reads `IX_ServiceRequest_SlaQueue`); if a new list screen needs an index, the index goes in the script AND a migration — not just one.

## 7. Error translation (the concurrency law)

| SQL | Meaning | HTTP |
|---|---|---|
| 2601 / 2627 on `UX_AssetAllocation_OneActivePerAsset` | someone else allocated first | 409 `Allocation.AlreadyActive` |
| 2601 / 2627 on `UX_RequestApprovalInstance_OnePending` | duplicate submission retry | 409 (return the existing run) |
| 2601 / 2627 on `UX_PhysicalVerification_ClientCapture` | the phone resent its own offline capture | **200** with the existing row — not an error |
| 2601 / 2627 on `UX_PhysicalVerification_OnePerAssetPerCycle` | another technician verified it first | 409 `Verification.AlreadyVerified`, naming who and when |
| 547 (CHECK) | invariant violated — usually a coding bug | 500 + alert, message never parroted to user |
| `DbUpdateConcurrencyException` | stale rowversion/SysStartTime | 412 |

A shared `SqlErrorTranslator` maps index name → stable error code; new filtered unique indexes must register a translation or the build's architecture test fails.

## 8. Data safety

- Encrypted-at-rest columns (`MfaSecretEncrypted`, `OsKeyEncrypted`, `LicenseKeyEncrypted`, `SmtpPasswordEncrypted`) are `byte[]` protected with ASP.NET Data Protection, purpose strings as commented in the script. They are excluded from audit, logging, and any `Select` that feeds a grid.
- Backups/restore and retention are ops concerns, but **hard DELETE of business rows is forbidden in code**: assets/contracts soft-delete; tickets close; approval history is undeletable by FK design (R2-12) — do not "fix" those FKs.
