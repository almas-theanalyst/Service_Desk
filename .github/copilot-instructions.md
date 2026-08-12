# AMS — Copilot instructions

The full instructions live in [`AGENTS.md`](../AGENTS.md) at the repository
root. Read it before generating code. This file is a short form of the rules
Copilot breaks most often; it does not replace that one.

## Shape

Modular monolith, .NET 10, Minimal API, CQRS vertical slices, EF Core, MSSQL.
Fifteen modules, one per database schema. Angular + DevExtreme front end,
Flutter audit app.

`[Assets]` holds **every** asset the company owns, not just IT — Revision 3.
The lookup is `AssetType` (never `AssetCategory`); `AssetClass` is the separate
accounting axis. There is **no `FieldAssets` module**; do not recreate it.

## Hard rules

- **No module references another module.** Cross-module links are the **id
  only** — no navigation property, no project reference. Use the other
  module's `PublicApi/` contract.
- **A handler never injects another module's `DbContext`.**
- **Business invariants belong to the database.** One holder per asset, one
  pending approval: filtered unique indexes. Catch SQL 2601/2627 → HTTP 409.
  Never pre-check with a read.
- **Handlers return `Result<T>`.** Exceptions are for bugs, not for "not
  found" or "already allocated".
- **Capability checks, never role names.**
- **Inject `IClock`.** `DateTime.UtcNow` is forbidden.
- **No AutoMapper.** Mapping is explicit static methods in `{Slice}Mapper.cs`.
- **Package versions live in `Directory.Packages.props`.** A `Version=`
  attribute in a `.csproj` is a build error.

## A slice is exactly seven files

`Command` *xor* `Query`, plus `Request`, `Response`, `Validator`, `Handler`,
`Mapper`, `Endpoint`. Nothing else goes in the folder. No `Common/` or
`Helpers/` folder anywhere in a module.

## Do not

- Suppress an analyzer, add `#pragma warning disable`, or relax a constraint
  to make code compile. The build being strict is intentional.
- Invent a convention. If `AGENTS.md` and `docs/` do not cover it, ask.
- Mention AI assistance in commit messages, comments or PR text.
